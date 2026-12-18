using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DominoRescue {
    public sealed class WorkshopGame : MonoBehaviour {
        Board board;
        readonly Board[] benches = new Board[4];
        Camera view;
        Transform scenery, kit, robot, bridge, bell, cursor, cursorArrow, starter, slip;
        bool orbiting, mouseWasInside;
        Vector2 lastOrbitMouse;
        float orbitYaw, targetYaw, yawVelocity;
        const float SceneScale=1.16f, InitialPitch=24f;
        float orbitPitch=InitialPitch, targetPitch=InitialPitch, pitchVelocity;
        float zoom=1f, targetZoom=1f, zoomVelocity;
        Vector3 pan, targetPan;
        bool panning;
        Vector2 lastPanMouse;
        float basePixelsPerUnit;
        const float MinZoom=.80f, MaxZoom=2.30f;
        readonly Dictionary<Cell,Transform> placed = new Dictionary<Cell,Transform>();
        readonly Dictionary<Color,Material> pigments = new Dictionary<Color,Material>();
        Shader paint;
        AudioSource speaker;
        AudioClip tick, thunk, chime, whoosh;
        Tool tool;
        int direction, unlocked;
        bool running, rescued, muted, hints, erasing, testedFirstBench;
        End? lastFailure;
        Cell? hover, hintCell;
        string note;
        GUIStyle big, small, medium, bodyText, button, center, leftButton, keyText;
        Texture2D dark, control, selected, dim, ivory, pale;
        static readonly Color InkDark=Ink(0x292025), UiPaper=Ink(0xffead0), UiQuiet=Ink(0xd9c4b0);
        static readonly Color SuccessGreen=Ink(0xb4ead2), Warning=Ink(0xffb297);
        static readonly Color Cream=Ink(0xffe9c4), Coral=Ink(0xed6954), Gold=Ink(0xf7ba54), Teal=Ink(0x4dbfae),
            Navy=Ink(0x14272a), Brass=Ink(0xc59349), Wood=Ink(0xab6441), Blue=Ink(0x2b7088);
        static readonly string[] Tools={"Domino","Ramp","Fan"};
        static readonly string[] ToolEffect={"Hits the next square","Jumps exactly 2 squares","Hits the first piece within 3"};
        static readonly string[] Dir={"right","up-right","up","up-left","left","down-left","down","down-right"};
        static readonly string[] DirGlyph={"→","↗","↑","↖","←","↙","↓","↘"};
        static readonly Vector3[] BoardDirection={Vector3.right,Vector3.forward,Vector3.left,Vector3.back};
        static Color Ink(uint rgb) => new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,1);
        static Vector3 Pos(Cell c) => new Vector3(c.X - 5,0,c.Z - 3.5f);
        static readonly Vector3 Home=new Vector3(-4,0,-2.25f);
        const int Free=3;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() {
            if(GameObject.Find("Domino Rescue Workshop")!=null)
                new GameObject("Workshop runtime").AddComponent<WorkshopGame>();
        }
        void Awake() {
            transform.localScale=Vector3.one*SceneScale;
            QualitySettings.vSyncCount=0; Application.targetFrameRate=60;
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
            paint=Resources.Load<Shader>("WorkshopLit");
            if(!paint) paint=Shader.Find("Diffuse");
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=Ink(0xa1adb4);
            var sun=new GameObject("Window light").AddComponent<Light>();
            sun.type=LightType.Directional; sun.color=Ink(0xffd7a2); sun.intensity=1.05f; sun.shadows=LightShadows.Soft;
            sun.transform.rotation=Quaternion.Euler(50,-28,0);
            QualitySettings.shadowDistance=36; QualitySettings.shadowResolution=ShadowResolution.Medium;
            var fill=new GameObject("Bench fill").AddComponent<Light>();
            fill.type=LightType.Directional; fill.color=Ink(0x92c9ff); fill.intensity=.29f; fill.transform.rotation=Quaternion.Euler(40,150,0);
            view=new GameObject("Bench camera").AddComponent<Camera>();
            view.orthographic=true; view.clearFlags=CameraClearFlags.SolidColor; view.backgroundColor=Ink(0x211819);
            FrameBench();
            BuildRoom();
            view.gameObject.AddComponent<AudioListener>();
            speaker=gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake=false;
            tick=Snd("Maple tick",.11f,520,26,.2f);
            thunk=Snd("Bridge latch",.20f,145,14,.36f);
            chime=Snd("Bench bell",.43f,760,6,.32f);
            whoosh=Snd("Air puff",.29f,98,12,.7f);
            unlocked=Mathf.Clamp(PlayerPrefs.GetInt("DominoRescue.Unlock",0),0,Free);
            muted=PlayerPrefs.GetInt("DominoRescue.Mute",0)!=0;
            Open(0);
        }
        static AudioClip Snd(string name,float len,float freq,float damp,float noise) {
            const int rate=22050;
            var data=new float[(int)(len*rate)];
            var rand=new System.Random((int)freq);
            for(int i=0;i<data.Length;i++) {
                float t=(float)i/rate;
                float tonal=Mathf.Sin(2*Mathf.PI*freq*t)+.32f*Mathf.Sin(2*Mathf.PI*freq*1.54f*t);
                data[i]=.36f*(tonal*(1-noise)+noise*((float)rand.NextDouble()*2-1))*Mathf.Exp(-damp*t)*Mathf.Min(1,i/45f)*Mathf.Min(1,(data.Length-i)/450f);
            }
            var clip=AudioClip.Create(name,data.Length,1,rate,false); clip.SetData(data,0); return clip;
        }
        void Play(AudioClip clip,float vol=.65f) { if(!muted) speaker.PlayOneShot(clip,vol); }
        Transform Group(string n,Transform parent,Vector3 p) {
            var t=new GameObject(n).transform;
            if (parent) t.SetParent(parent,false);
            t.localPosition=p;
            return t;
        }
        Material Pigment(Color c) {
            if(pigments.TryGetValue(c,out var m)) return m;
            m=new Material(paint); m.color=c; pigments.Add(c,m); return m;
        }
        Transform Shape(string name,PrimitiveType type,Transform parent,Vector3 p,Vector3 dims,Color color) {
            var obj=GameObject.CreatePrimitive(type);
            obj.name=name;
            var collider=obj.GetComponent<Collider>(); if(collider) Destroy(collider);
            var t=obj.transform;
            t.SetParent(parent,false); t.localPosition=p; t.localScale=dims;
            var render=obj.GetComponent<MeshRenderer>(); render.sharedMaterial=Pigment(color);
            return t;
        }
        Transform Box(string n,Transform p,float x,float y,float z,float w,float h,float d,Color c) =>
            Shape(n,PrimitiveType.Cube,p,new Vector3(x,y,z),new Vector3(w,h,d),c);
        Transform Orb(string n,Transform p,float x,float y,float z,float w,float h,float d,Color c) =>
            Shape(n,PrimitiveType.Sphere,p,new Vector3(x,y,z),new Vector3(w,h,d),c);
        Transform Disk(string n,Transform p,float x,float y,float z,float w,float h,float d,Color c) =>
            Shape(n,PrimitiveType.Cylinder,p,new Vector3(x,y,z),new Vector3(w,h,d),c);
        void Open(int index) {
            StopAllCoroutines();
            if(scenery) Destroy(scenery.gameObject);
            placed.Clear();
            board=benches[index] ?? (benches[index]=new Board(index)); tool=Tool.Domino; direction=0; running=false; rescued=false; hints=false;
            SetOrbit(false);
            FitCamera();
            hover=null; hintCell=null; erasing=false; lastFailure=null;
            note=null;
            scenery=Group("Workshop",transform,Vector3.zero);
            kit=Group("Player parts",scenery,Vector3.zero);
            BuildBench();
            starter=BuildPart(scenery,board.Starter,new Part(Tool.Domino,0),true);
            bell=Group("Rescue bell",scenery,Pos(board.Bell));
            Box("Bell base",bell,0,.08f,0,.72f,.16f,.65f,Navy);
            Orb("Brass bell",bell,0,.28f,0,.62f,.44f,.62f,Gold);
            Orb("Button",bell,0,.55f,0,.15f,.12f,.15f,Coral);
            robot=MakeRobot();
            cursor=Group("Placement cursor",scenery,Vector3.zero);
            Box("Cursor outline front",cursor,0,.024f,-.47f,.94f,.035f,.045f,Cream);
            Box("Cursor outline rear",cursor,0,.024f,.47f,.94f,.035f,.045f,Cream);
            Box("Cursor outline left",cursor,-.47f,.024f,0,.045f,.035f,.94f,Cream);
            Box("Cursor outline right",cursor,.47f,.024f,0,.045f,.035f,.94f,Cream);
            cursorArrow=Group("Placement direction",cursor,Vector3.zero);
            Arrow(cursorArrow,Cream,.035f);
            cursor.gameObject.SetActive(false);
            slip=Group("Chain stop marker",scenery,Vector3.zero);
            Box("Failed step",slip,0,.04f,0,.55f,.075f,.11f,Coral).localRotation=Quaternion.Euler(0,45,0);
            Box("Failed step",slip,0,.04f,0,.55f,.075f,.11f,Coral).localRotation=Quaternion.Euler(0,-45,0);
            slip.gameObject.SetActive(false);
            RenderParts();
        }
        void BuildRoom() {
            var room=Group("Toymaker studio",transform,Vector3.zero);
            Box("Warm cork floor",room,0,-4.10f,0,47,.38f,47,Ink(0x534044));
            for(int z=-6;z<=6;z++) for(int x=-6;x<=6;x++) {
                var swap=(x+z)%2==0;
                if(Mathf.Abs(x)>4 || Mathf.Abs(z)>4) continue;
                Box("Parquet block",room,x*5f,-3.91f,z*5f,4.98f,.04f,4.98f,
                    swap?Ink(0x684d4a):Ink(0x5d4544));
                for(int i=-1;i<=1;i+=2)
                    Box("Inlaid parquet seam",room,x*5f+(swap?i*.83f:0),-3.887f,z*5f+(swap?0:i*.83f),swap?.026f:4.91f,.01f,swap?4.91f:.026f,Ink(0x4f3a39));
            }
            Box("Workshop rug",room,0,-3.79f,0,19.7f,.15f,14.5f,Ink(0x283e49));
            for(int side=-1;side<=1;side+=2) {
                Box("Woven border",room,0,-3.706f,side*6.98f,19.15f,.028f,.12f,Ink(0xbb884e));
                Box("Woven border",room,side*9.56f,-3.706f,0,.12f,.028f,14.0f,Ink(0xbb884e));
                Box("Bench cross brace",room,side*5.95f,-2.75f,0,.42f,.31f,8.25f,Ink(0x724b3a));
                for(int end=-1;end<=1;end+=2) {
                    Box("Bench leg",room,side*6.00f,-2.24f,end*4.08f,.64f,3.13f,.64f,Ink(0x895a40));
                    Box("Bench foot",room,side*6.00f,-3.63f,end*4.08f,.74f,.23f,.74f,Navy);
                }
            }
            // Low silhouettes keep the orbit clear, even from behind the workbench.
            var cart=Group("Paint and spare parts cart",room,new Vector3(8.65f,-3.83f,-1.7f));
            Box("Teal cart",cart,0,.61f,0,1.35f,1.18f,2.58f,Ink(0x385e60));
            Box("Maple cart top",cart,0,1.26f,0,1.48f,.16f,2.68f,Ink(0xbd8052));
            for(int z=-1;z<=1;z++){
                Box("Spare parts drawer",cart,-.677f,.75f,z*.75f,.10f,.49f,.66f,Ink(0x486f6c));
                Box("Brass cup pull",cart,-.754f,.78f,z*.75f,.065f,.09f,.25f,Brass);
                Disk("Paint tin",cart,0,1.50f,z*.67f,.39f,.17f,.39f,z<0?Coral:z==0?Gold:Teal);
                Disk("Tin lid",cart,0,1.675f,z*.67f,.40f,.025f,.40f,Cream);
            }
            var chest=Group("Toy parts chest",room,new Vector3(-8.4f,-3.81f,1.8f));
            chest.localRotation=Quaternion.Euler(0,-9,0);
            Box("Chest",chest,0,.46f,0,1.72f,.86f,2.05f,Ink(0x995d47));
            Box("Chest rim",chest,0,.91f,0,1.86f,.17f,2.21f,Ink(0xc18a61));
            Box("Chest label",chest,0,.61f,-1.035f,.68f,.26f,.035f,Cream);
            for(int i=0;i<4;i++) {
                var toy=Group("Wood toy in box",chest,new Vector3(-.54f+i*.36f,1.08f,.10f+(i%2)*.36f));
                toy.localRotation=Quaternion.Euler(0,18+i*39,0);
                Box("Color block",toy,0,0,0,.28f,.31f,.46f,i%2==0?Blue:Coral);
            }
            var stool=Group("Round maker stool",room,new Vector3(-3.9f,-3.70f,-6.8f));
            Disk("Seat",stool,0,1.06f,0,1.28f,.105f,1.28f,Ink(0xa75348));
            for(int i=0;i<3;i++) {
                float a=i*2.0944f;
                Box("Stool leg",stool,Mathf.Cos(a)*.41f,.49f,Mathf.Sin(a)*.41f,.12f,1f,.12f,Ink(0xb6815d));
            }
        }
        void BenchProps(Transform parent) {
            // Keep all clutter in the two side gutters, outside the placement grid.
            var plan=Group("Pip's repair plan",parent,new Vector3(-6.30f,-.264f,-.95f));
            plan.localRotation=Quaternion.Euler(0,7,0);
            Box("Blueprint paper",plan,0,.015f,0,1.10f,.026f,1.75f,Ink(0x376778));
            Box("Blueprint margin",plan,-.45f,.033f,0,.015f,.008f,1.57f,Ink(0x8abbbe));
            Box("Blueprint footprint",plan,0,.033f,.18f,.59f,.007f,.39f,Ink(0x9cc9c9));
            Box("Blueprint diagram",plan,.05f,.037f,-.24f,.36f,.009f,.25f,Ink(0x53808b));
            for(int i=0;i<4;i++) Box("Blueprint rule",plan,0,.033f,-.54f+i*.072f,.56f,.008f,.013f,Ink(0x8abbbe));
            var pencil=Box("Yellow pencil",plan,.35f,.066f,-.03f,.07f,.065f,1.20f,Gold);
            pencil.localRotation=Quaternion.Euler(0,13,0);
            var spares=Group("Tray of spare dominoes",parent,new Vector3(6.28f,-.263f,.51f));
            Box("Spare tray",spares,0,.044f,0,1.17f,.10f,2.12f,Ink(0x754839));
            for(int i=-1;i<=1;i+=2) Box("Tray edge",spares,i*.55f,.13f,0,.08f,.10f,2.10f,Ink(0xcd9866));
            for(int i=0;i<5;i++) {
                var spare=Group("Paint sample domino",spares,new Vector3(0,.127f,-.75f+i*.37f));
                spare.localRotation=Quaternion.Euler(0,(i%2==0?1:-1)*11,0);
                Box("Spare tile",spare,0,0,0,.71f,.13f,.29f,i%3==0?Coral:i%3==1?Teal:Gold);
                for(int dot=-1;dot<=1;dot+=2) Orb("Spare tile pip",spare,dot*.18f,.075f,0,.074f,.026f,.074f,Cream);
            }
            var reel=Group("Workshop thread spool",parent,new Vector3(-6.22f,-.266f,2.29f));
            Disk("Spool bottom",reel,0,.06f,0,.77f,.060f,.77f,Ink(0xcf995b));
            Disk("Red thread",reel,0,.26f,0,.58f,.145f,.58f,Coral);
            Disk("Spool top",reel,0,.47f,0,.77f,.060f,.77f,Ink(0xcf995b));
            Disk("Spool core",reel,0,.54f,0,.24f,.021f,.24f,Ink(0x614339));
        }
        void BuildBench() {
            BenchProps(scenery);
            Box("Maple bench",scenery,0,-.53f,0,14.3f,.48f,10.3f,Wood);
            Box("Long apron",scenery,0,-.86f,0,12.9f,.27f,8.65f,Ink(0x724b3a));
            for(int side=-1;side<=1;side+=2) {
                Box("Maple end trim",scenery,side*7.05f,-.356f,0,.24f,.24f,10.30f,Ink(0xd49562));
                Box("Maple edge trim",scenery,0,-.356f,side*5.03f,14.03f,.24f,.24f,Ink(0xd49562));
                for(int stripe=0;stripe<3;stripe++)
                    Box("End grain",scenery,0,-.46f-stripe*.05f,side*5.17f,13.65f,.015f,.015f,stripe%2==0 ? Ink(0x8c5038) : Ink(0xdd9964));
                for(int end=-1;end<=1;end+=2)
                    Disk("Brass table pin",scenery,side*6.47f,-.272f,end*4.42f,.26f,.023f,.26f,Brass);
            }
            for(int z=0;z<Board.Depth;z++) for(int x=0;x<Board.Width;x++) {
                var c=new Cell(x,z); var p=Pos(c);
                bool water=board.Water.Contains(c) || (x==5 && z<3);
                var color=water ? Blue : z<3 ? Ink((x+z)%2==0 ? 0x875644u : 0x8d5a47u) : Ink((x+z)%2==0 ? 0x285d57u : 0x2f675eu);
                Box("Work mat cell",scenery,p.x,water?-.21f:-.105f,p.z,.974f,water?.15f:.21f,.974f,color);
                if(water) {
                    Box("Channel highlight",scenery,p.x-.19f,-.126f,p.z+.19f,.032f,.022f,.43f,Ink(0x4893a4));
                    Box("Channel highlight",scenery,p.x+.23f,-.126f,p.z-.14f,.021f,.022f,.32f,Ink(0x367d99));
                }
                if(board.Solid.Contains(c)) {
                    Box("Brass stop",scenery,p.x,.22f,p.z,.84f,.44f,.83f,Brass);
                    for(int j=-1;j<=1;j++) Box("Block stripe",scenery,p.x+j*.2f,.445f,p.z,.07f,.018f,.71f,Navy);
                }
            }
            for(int i=0;i<8;i++) {
                float x=-4+i*1.16f;
                if(Mathf.Abs(x)>.7f) Box("Robot lane stripe",scenery,x,.014f,-2.88f,.52f,.024f,.065f,Brass);
            }
            bridge=Group("Hinged bridge",scenery,new Vector3(.55f,.08f,-2.25f));
            for(int i=0;i<6;i++) Box("Bridge slat",bridge,-.11f-i*.177f,0,0,.16f,.13f,.91f,Ink(i%2==0?0xeaaf69u:0xd89558u));
            Box("Rail",bridge,-.55f,-.06f,.38f,1.13f,.11f,.08f,Brass);
            Box("Rail",bridge,-.55f,-.06f,-.38f,1.13f,.11f,.08f,Brass);
            bridge.localRotation=Quaternion.Euler(0,0,-74);
            var garage=Group("Robot dock",scenery,new Vector3(4.65f,0,-2.25f));
            Box("Left pillar",garage,0,.57f,-.63f,.26f,1.14f,.22f,Cream);
            Box("Right pillar",garage,0,.57f,.63f,.26f,1.14f,.22f,Cream);
            Box("Garage crossbeam",garage,0,1.16f,0,.40f,.26f,1.56f,Teal);
            Box("Garage floor",garage,.12f,.04f,0,.92f,.08f,1.38f,Gold);
            for(int j=-1;j<=1;j++) Box("Dock stripe",garage,.12f,.087f,j*.31f,.49f,.014f,.08f,Brass);
        }
        Transform MakeRobot() {
            var t=Group("Pip",scenery,Home);
            Box("Tin body",t,0,.47f,0,.47f,.48f,.44f,Teal);
            Box("Chest badge",t,.244f,.50f,0,.035f,.20f,.25f,Gold);
            Box("Tin head",t,.015f,.91f,0,.44f,.32f,.46f,Teal);
            Box("Faceplate",t,.243f,.925f,0,.055f,.24f,.36f,Cream);
            Orb("Eye",t,.276f,.967f,-.09f,.04f,.066f,.055f,Navy);
            Orb("Eye",t,.276f,.967f,.09f,.04f,.066f,.055f,Navy);
            Box("Smile",t,.269f,.884f,0,.034f,.028f,.09f,Navy);
            for(int side=-1;side<=1;side+=2) {
                Disk("Shoulder",t,0,.52f,side*.26f,.19f,.045f,.19f,Brass).localRotation=Quaternion.Euler(90,0,0);
                Box("Arm",t,0,.38f,side*.29f,.14f,.26f,.115f,Coral);
                Box("Boot",t,.065f,.11f,side*.14f,.31f,.22f,.17f,Navy);
            }
            Box("Antenna",t,0,1.115f,0,.045f,.15f,.045f,Brass);
            Orb("Antenna bead",t,0,1.22f,0,.11f,.11f,.11f,Gold);
            return t;
        }
        void Arrow(Transform t,Color c,float y) {
            Box("Direction stem",t,.18f,y,0,.20f,.025f,.044f,c);
            Box("Direction feather",t,.29f,y,-.047f,.143f,.025f,.039f,c).localRotation=Quaternion.Euler(0,-37,0);
            Box("Direction feather",t,.29f,y,.047f,.143f,.025f,.039f,c).localRotation=Quaternion.Euler(0,37,0);
        }
        Transform BuildPart(Transform parent,Cell cell,Part part,bool isStarter=false) {
            var orient=Group(isStarter?"Trigger":"Part " + cell,parent,Pos(cell));
            orient.localRotation=Quaternion.Euler(0,-90*part.Direction,0);
            var body=Group("Moving parts",orient,Vector3.zero);
            var main=isStarter ? Gold : part.Tool==Tool.Domino ? Coral : part.Tool==Tool.Ramp ? Gold : Teal;
            Box("Tool base",orient,0,.034f,0,.81f,.068f,.81f,Ink(0x23443f));
            Arrow(orient,Cream,.085f);
            if(part.Tool==Tool.Domino) {
                Box("Painted domino",body,-.15f,.42f,0,.28f,.84f,.66f,main);
                for(int i=-1;i<=1;i++) Orb("Painted dot",body,-.004f,.60f,i*.17f,.025f,.089f,.089f,Cream);
                Orb("Painted dot",body,-.004f,.27f,0,.025f,.100f,.100f,Cream);
                Box("Divider",body,-.004f,.42f,0,.029f,.037f,.53f,Cream);
            } else if(part.Tool==Tool.Ramp) {
                Box("Ramp foot",body,-.12f,.09f,0,.58f,.16f,.54f,Wood);
                Box("Maple incline",body,-.10f,.23f,0,.66f,.15f,.58f,main).localRotation=Quaternion.Euler(0,0,26);
                Orb("Launch marble",body,-.32f,.32f,0,.155f,.155f,.155f,Teal);
            } else {
                Box("Fan base",body,-.12f,.12f,0,.46f,.15f,.49f,main);
                Box("Fan upright",body,-.15f,.34f,0,.13f,.36f,.13f,main);
                Orb("Fan housing",body,-.20f,.55f,0,.17f,.49f,.49f,Navy);
                var rotor=Group("Fan rotor",body,new Vector3(-.09f,.55f,0));
                for(int i=0;i<3;i++) {
                    var blade=Group("Fan vane",rotor,Vector3.zero); blade.localRotation=Quaternion.Euler(i*120,0,0);
                    Orb("Vane",blade,0,.115f,0,.045f,.22f,.12f,Gold);
                }
                Orb("Fan hub",body,-.057f,.55f,0,.10f,.13f,.13f,Coral);
            }
            return orient;
        }
        // Scale for readability, then use the full actual viewport at every aspect ratio.
        float Scale => Mathf.Max(.10f,Mathf.Min(1.20f,Mathf.Min(Screen.width/540f,Screen.height/450f)));
        float UiWidth => Screen.width/Scale;
        float UiHeight => Screen.height/Scale;
        bool Compact => UiWidth<760f;
        Rect Header => new Rect(12,10,UiWidth-24,Compact?88:77);
        Rect Tray => new Rect(12,UiHeight-(Compact?165:143),UiWidth-24,Compact?155:133);
        Rect CompletePanel => new Rect((UiWidth-480)*.5f,(UiHeight-212)*.5f,480,212);
        Vector2 UiMouse => new Vector2(Input.mousePosition.x/Scale,(Screen.height-Input.mousePosition.y)/Scale);
        Rect UiArea => new Rect(0,0,UiWidth,UiHeight);
        static readonly Cell FirstPlacement=new Cell(2,4);
        bool ShowFirstTile => board.Index==0 && !testedFirstBench && board.Parts.Count==0 && !hints;
        bool OnControls() => !UiArea.Contains(UiMouse) || Header.Contains(UiMouse) || Tray.Contains(UiMouse) ||
            (rescued && CompletePanel.Contains(UiMouse));
        void AdjustZoom(float steps) => targetZoom=Mathf.Clamp(targetZoom*Mathf.Pow(1.19f,steps),MinZoom,MaxZoom);
        void FitCamera() { targetZoom=1; targetPan=Vector3.zero; }
        void SetOrbit(bool enabled) {
            orbiting=enabled; hover=null; panning=false;
            lastOrbitMouse=(Vector2)Input.mousePosition;
            mouseWasInside=UiArea.Contains(UiMouse);
            targetYaw=orbitYaw; targetPitch=orbitPitch;
            yawVelocity=0; pitchVelocity=0;
            if(!enabled && hints && hintCell.HasValue) FindHint();
        }
        void FrameBench() {
            float dt=Time.unscaledDeltaTime;
            if(dt>0) {
                orbitYaw=Mathf.SmoothDampAngle(orbitYaw,targetYaw,ref yawVelocity,.115f,Mathf.Infinity,dt);
                orbitPitch=Mathf.SmoothDamp(orbitPitch,targetPitch,ref pitchVelocity,.135f,Mathf.Infinity,dt);
            }
            var rotation=Quaternion.Euler(orbitPitch,orbitYaw,0);
            var right=rotation*Vector3.right;
            var up=rotation*Vector3.up;
            if(dt>0) {
                zoom=Mathf.SmoothDamp(zoom,targetZoom,ref zoomVelocity,.11f,Mathf.Infinity,dt);
                pan=Vector3.Lerp(pan,targetPan,1-Mathf.Exp(-19*dt));
            }
            var hdr=Header; var tray=Tray;
            float halfWidth=(Mathf.Abs(right.x)*5.60f+Mathf.Abs(right.z)*4.05f)*SceneScale;
            float halfHeight=(Mathf.Abs(up.x)*5.60f+Mathf.Abs(up.z)*4.05f+Mathf.Abs(up.y)*.78f)*SceneScale;
            float upper=hdr.yMax+28, lower=tray.yMin-10;
            basePixelsPerUnit=Mathf.Max(1,Mathf.Min((UiWidth-53)*.5f*Scale/halfWidth,(lower-upper)*.5f*Scale/halfHeight));
            float pixelsPerUnit=basePixelsPerUnit*zoom;
            view.orthographicSize=Screen.height/(2*pixelsPerUnit);
            float centerY=(upper+lower)*.5f;
            float verticalOffset=(UiHeight*.5f-centerY)*Scale/pixelsPerUnit;
            var target=transform.TransformPoint(new Vector3(0,.53f,0))+pan-up*verticalOffset;
            view.transform.SetPositionAndRotation(target-(rotation*Vector3.forward)*15,rotation);
        }
        int ScreenDirection(int boardDirection) {
            var dir=BoardDirection[boardDirection];
            float horizontal=Vector3.Dot(view.transform.right,dir);
            float vertical=Vector3.Dot(view.transform.up,dir);
            int octant=Mathf.RoundToInt(Mathf.Atan2(vertical,horizontal)*4/Mathf.PI);
            return (octant+8)%8;
        }
        void Update() {
            var mouse=(Vector2)Input.mousePosition;
            bool inside=Application.isFocused && UiArea.Contains(UiMouse);
            if(Input.GetMouseButtonDown(2) && inside && !running && !rescued) SetOrbit(!orbiting);
            if(orbiting) {
                if(Input.GetKeyDown(KeyCode.Escape)) SetOrbit(false);
                else {
                    if(inside && mouseWasInside) {
                        var delta=(mouse-lastOrbitMouse)/Mathf.Max(.1f,Scale);
                        targetYaw=Mathf.Repeat(targetYaw+delta.x*.70f,360f);
                        targetPitch=Mathf.Clamp(targetPitch+delta.y*.10f,22f,35f);
                    }
                    float turn=(Input.GetKey(KeyCode.RightArrow)?1f:0f)-(Input.GetKey(KeyCode.LeftArrow)?1f:0f);
                    targetYaw=Mathf.Repeat(targetYaw+turn*100f*Time.unscaledDeltaTime,360f);
                }
            }
            lastOrbitMouse=mouse; mouseWasInside=inside;
            bool overBoard=inside && !OnControls();
            bool shift=Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if(overBoard && !rescued && Mathf.Abs(Input.mouseScrollDelta.y)>.001f)
                AdjustZoom(Mathf.Clamp(Input.mouseScrollDelta.y,-2,2));
            if(!rescued && Input.GetKeyDown(KeyCode.Home)) FitCamera();
            if(!orbiting && overBoard && shift && Input.GetMouseButtonDown(0)) {
                panning=true; lastPanMouse=mouse;
            }
            if(panning) {
                if(!inside || !Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) panning=false;
                else {
                    var delta=mouse-lastPanMouse;
                    float pixel=Mathf.Max(1,basePixelsPerUnit*zoom);
                    var right=view.transform.right;
                    var forward=Vector3.ProjectOnPlane(view.transform.forward,Vector3.up).normalized;
                    var vertical=Mathf.Max(.34f,Vector3.Dot(view.transform.up,forward));
                    targetPan-=right*(delta.x/pixel)+forward*(delta.y/(pixel*vertical));
                    targetPan.x=Mathf.Clamp(targetPan.x,-5.5f*SceneScale,5.5f*SceneScale);
                    targetPan.z=Mathf.Clamp(targetPan.z,-4f*SceneScale,4f*SceneScale);
                    lastPanMouse=mouse;
                }
            }
            FrameBench();
            hover=null;
            if(!running && !rescued && !orbiting && !panning && !shift && overBoard) {
                Ray ray=view.ScreenPointToRay(Input.mousePosition);
                var plane=new Plane(Vector3.up,Vector3.zero);
                if(plane.Raycast(ray,out float distance)) {
                    var p=transform.InverseTransformPoint(ray.GetPoint(distance));
                    var cell=new Cell(Mathf.FloorToInt(p.x+5.5f),Mathf.FloorToInt(p.z+4));
                    if(board.Editable(cell)) hover=cell;
                }
            }
            if(!running && !rescued && !orbiting) {
                if(Input.GetKeyDown(KeyCode.Alpha1)) Choose(Tool.Domino);
                if(Input.GetKeyDown(KeyCode.Alpha2)) Choose(Tool.Ramp);
                if(Input.GetKeyDown(KeyCode.Alpha3)) Choose(Tool.Fan);
                if(Input.GetKeyDown(KeyCode.R)) Rotate();
                if(Input.GetKeyDown(KeyCode.Z)) Undo();
                if(Input.GetKeyDown(KeyCode.H)) Hint();
                if(hover.HasValue) {
                    if(Input.GetMouseButtonDown(1) || (erasing && Input.GetMouseButtonDown(0))) Remove(hover.Value);
                    else if(Input.GetMouseButtonDown(0)) Put(hover.Value);
                }
            }
            if(Input.GetKeyDown(KeyCode.Space) && !running && !rescued && !orbiting) Test();
            if(Input.GetKeyDown(KeyCode.Escape)) {
                if(running) StopTest();
                else if(erasing) erasing=false;
            }
            if(rescued && Input.GetKeyDown(KeyCode.Return)) Next();
            cursor.gameObject.SetActive(hover.HasValue);
            if(hover.HasValue) {
                cursor.localPosition=Pos(hover.Value);
                cursor.rotation=Quaternion.Euler(0,-90*direction,0);
                cursorArrow.gameObject.SetActive(!erasing);
            }
            if(!running && !rescued) robot.localPosition=Home+Vector3.up*(.024f+.024f*Mathf.Sin(Time.unscaledTime*4));
        }
        void Choose(Tool t) {
            if(board.Limit[(int)t]<=0) return;
            tool=t; erasing=false; note=null; Play(tick,.18f);
        }
        void Put(Cell c) {
            if(board.Set(c,new Part(tool,direction))) { Play(tick,.43f); Updated(); }
            else if(board.Remaining(tool)==0) note=$"Out of {Tools[(int)tool].ToLowerInvariant()} pieces. Remove one to get it back.";
        }
        void Remove(Cell c) {
            if(board.Remove(c)) { Play(tick,.27f); Updated(); }
            else if(erasing) note="Pick an existing piece to remove.";
        }
        void Rotate() {
            erasing=false; direction=(direction+1)%4; note=null;
            Play(tick,.2f);
        }
        void Updated() {
            hintCell=null; lastFailure=null; note=null;
            if(hints) FindHint();
            RenderParts(); slip.gameObject.SetActive(false);
        }
        void RenderParts() {
            foreach(var t in placed.Values) Destroy(t.gameObject);
            placed.Clear();
            foreach(var p in board.Parts) placed.Add(p.Key,BuildPart(kit,p.Key,p.Value));
        }
        void Undo() {
            if(board.Undo()) { Updated(); Play(tick,.24f); }
            else note="Nothing to undo yet.";
        }
        Vector2 ScreenPoint(Vector3 p) {
            var v=view.WorldToScreenPoint(transform.TransformPoint(p));
            return new Vector2(v.x/Scale,(Screen.height-v.y)/Scale);
        }
        void Hint() {
            hints=!hints;
            hintCell=null;
            lastFailure=null; slip.gameObject.SetActive(false);
            if(!hints) { note=null; return; }
            FindHint();
        }
        void FindHint() {
            foreach(var step in Board.Solution(board.Index)) {
                if(board.Parts.TryGetValue(step.Item1,out var current) && current.Tool==step.Item2.Tool && current.Direction==step.Item2.Direction) continue;
                hintCell=step.Item1;
                note=$"Place a {Tools[(int)step.Item2.Tool].ToLowerInvariant()} pointing {DirGlyph[ScreenDirection(step.Item2.Direction)]} on the marked square.";
                return;
            }
            note="The hint route is ready. Press Test chain.";
        }
        void Test() {
            if(running || rescued) return;
            if(board.Parts.Count==0) {
                note=board.Index==0 ? "Place a domino on the highlighted square first." : "Place a piece next to Start first.";
                return;
            }
            if(board.Index==0) testedFirstBench=true;
            hintCell=null; lastFailure=null; slip.gameObject.SetActive(false);
            note=null; running=true;
            StartCoroutine(Animate(board.Trace()));
        }
        void Restore() {
            var pulse=scenery.Find("Pulse"); if(pulse) Destroy(pulse.gameObject);
            starter.GetChild(0).localRotation=Quaternion.identity;
            bridge.localRotation=Quaternion.Euler(0,0,-74);
            robot.localPosition=Home; robot.localRotation=Quaternion.identity;
            bell.localRotation=Quaternion.identity;
            RenderParts();
        }
        void StopTest() {
            StopAllCoroutines();
            running=false; rescued=false;
            Restore(); note="Test stopped. Your pieces are still in place.";
        }
        IEnumerator Animate(Run solution) {
            for(int i=0;i<solution.Activated.Count;i++) {
                var loc=solution.Activated[i];
                var part=i==0 ? new Part(Tool.Domino,0) : board.Parts[loc];
                var root=i==0 ? starter : placed[loc];
                var body=root.GetChild(0);
                var target=i+1<solution.Activated.Count ? solution.Activated[i+1] : solution.Stop;
                Play(part.Tool==Tool.Fan ? whoosh : tick,part.Tool==Tool.Fan ? .4f : .51f);
                if(part.Tool==Tool.Domino) {
                    for(float time=0;time<.18f;time+=Time.deltaTime) {
                        body.localRotation=Quaternion.Euler(0,0,-Mathf.Lerp(0,70,Mathf.SmoothStep(0,1,time/.18f)));
                        yield return null;
                    }
                    body.localRotation=Quaternion.Euler(0,0,-70);
                } else {
                    var prior=scenery.Find("Pulse"); if(prior) Destroy(prior.gameObject);
                    var marble=body.Find("Launch marble"); if(marble) marble.gameObject.SetActive(false);
                    var pulse=Orb("Pulse",scenery,0,0,0,.17f,.17f,.17f,part.Tool==Tool.Fan ? Cream : Teal);
                    Vector3 a=Pos(loc), b=Pos(target);
                    for(float time=0;time<.35f;time+=Time.deltaTime) {
                        float f=Mathf.Clamp01(time/.35f);
                        pulse.localPosition=Vector3.Lerp(a,b,f)+Vector3.up*(.25f+Mathf.Sin(f*Mathf.PI)*(part.Tool==Tool.Ramp?.74f:.09f));
                        if(part.Tool==Tool.Fan) body.Find("Fan rotor").Rotate(24,0,0);
                        yield return null;
                    }
                    Destroy(pulse.gameObject);
                }
            }
            if(solution.Outcome!=End.Delivered) {
                var stop=Board.Inside(solution.Stop) ? solution.Stop : solution.Activated[solution.Activated.Count-1];
                slip.localPosition=Pos(stop)+Vector3.up*(board.Solid.Contains(stop)?.50f:.085f);
                slip.gameObject.SetActive(true);
                lastFailure=solution.Outcome;
                note=null;
                Play(thunk,.20f);
                yield return new WaitForSeconds(.52f);
                Restore(); running=false; yield break;
            }
            Play(chime,.7f);
            for(float time=0;time<.50f;time+=Time.deltaTime) {
                float progress=Mathf.SmoothStep(0,1,time/.50f);
                bridge.localRotation=Quaternion.Euler(0,0,Mathf.Lerp(-74,0,progress));
                bell.localRotation=Quaternion.Euler(0,0,Mathf.Sin(time*43)*(1-progress)*12);
                yield return null;
            }
            bridge.localRotation=bell.localRotation=Quaternion.identity;
            Play(thunk,.46f);
            for(float t=0;t<2.4f;t+=Time.deltaTime) {
                robot.localPosition=Vector3.Lerp(Home,new Vector3(4.6f,0,-2.25f),Mathf.Clamp01(t/2.4f))+Vector3.up*(.07f*Mathf.Abs(Mathf.Sin(t*16)));
                robot.localRotation=Quaternion.Euler(0,0,Mathf.Sin(t*18)*4);
                yield return null;
            }
            robot.localPosition=new Vector3(4.6f,0,-2.25f);
            robot.localRotation=Quaternion.identity;
            if(board.Index<Free && unlocked<=board.Index) {
                unlocked=board.Index+1; PlayerPrefs.SetInt("DominoRescue.Unlock",unlocked); PlayerPrefs.Save();
            }
            Play(chime,.45f); running=false; rescued=true; note=null;
        }
        void Next() {
            if(board.Index < Free) Open(board.Index+1);
            else { rescued=false; Restore(); note=null; }
        }
        Texture2D Swatch(Color c) {
            var tex=new Texture2D(1,1,TextureFormat.RGBA32,false);
            tex.SetPixel(0,0,c); tex.Apply();
            return tex;
        }
        void Styles() {
            if(big!=null) return;
            dark=Swatch(InkDark); control=Swatch(Ink(0x47343b)); selected=Swatch(Ink(0x596755));
            dim=Swatch(Ink(0x35282f)); ivory=Swatch(Color.white); pale=Swatch(Ink(0xf6d383));
            big=new GUIStyle(GUI.skin.label){fontSize=28,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft};
            small=new GUIStyle(GUI.skin.label){fontSize=14,alignment=TextAnchor.MiddleLeft};
            bodyText=new GUIStyle(small){fontSize=16,wordWrap=true};
            medium=new GUIStyle(small){fontSize=17,fontStyle=FontStyle.Bold};
            center=new GUIStyle(medium){alignment=TextAnchor.MiddleCenter};
            keyText=new GUIStyle(small){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
            foreach(var st in new[]{big,small,bodyText,medium,center,keyText}) {
                st.normal.textColor=UiPaper;
                st.padding=new RectOffset(0,0,0,0);
            }
            button=new GUIStyle(GUI.skin.button){fontSize=14,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
            button.normal.textColor=UiPaper; button.hover.textColor=Color.white; button.active.textColor=Color.white;
            button.normal.background=control; button.hover.background=selected; button.active.background=selected;
            button.onNormal.background=selected; button.onHover.background=selected;
            button.border=new RectOffset(0,0,0,0);
            button.padding=new RectOffset(0,0,0,0);
            leftButton=new GUIStyle(button){alignment=TextAnchor.MiddleLeft};
        }
        void Fill(Rect r, Color color) {
            var previous=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(r,ivory);
            GUI.color=previous;
        }
        void TextAt(Rect r,string text,GUIStyle style,Color color) {
            var previous=style.normal.textColor;
            style.normal.textColor=color;
            GUI.Label(r,text,style);
            style.normal.textColor=previous;
        }
        bool Btn(Rect rect,string caption,bool enabled=true,bool lit=false,bool primary=false,GUIStyle style=null) {
            var st=style ?? button;
            var previousColor=st.normal.textColor;
            var previousBackground=st.normal.background;
            st.normal.background=!enabled ? dim : primary ? pale : lit ? selected : control;
            if(primary && enabled) st.normal.textColor=InkDark;
            var old=GUI.enabled;
            GUI.enabled=enabled && old;
            bool clicked=GUI.Button(rect,caption,st);
            GUI.enabled=old; st.normal.background=previousBackground; st.normal.textColor=previousColor;
            return clicked;
        }
        void Panel(Rect area,Color accent) {
            Fill(new Rect(area.x+2,area.y+4,area.width,area.height),Ink(0x0b161a));
            GUI.DrawTexture(area,dark);
            Fill(new Rect(area.x,area.y,area.width,2),accent);
        }
        void Marker(Vector3 world,string label,Color accent) {
            var p=ScreenPoint(world);
            float width=Mathf.Max(64,small.CalcSize(new GUIContent(label)).x+18);
            var badge=new Rect(p.x-width*.5f,p.y-25,width,21);
            if(badge.xMin<12 || badge.xMax>UiWidth-12 || badge.yMin<Header.yMax || p.y+5>Tray.yMin) return;
            GUI.DrawTexture(badge,dark);
            Fill(new Rect(badge.x,badge.yMax-2,badge.width,2),accent);
            TextAt(badge,label,keyText,UiPaper);
            Fill(new Rect(p.x-1,p.y-4,2,9),accent);
        }
        void Outline(Rect r,Color accent,float weight=2f) {
            Fill(new Rect(r.x,r.y,r.width,weight),accent);
            Fill(new Rect(r.x,r.yMax-weight,r.width,weight),accent);
            Fill(new Rect(r.x,r.y,weight,r.height),accent);
            Fill(new Rect(r.xMax-weight,r.y,weight,r.height),accent);
        }
        void Guide(Cell c,bool first) {
            var p=ScreenPoint(Pos(c)+Vector3.up*.05f);
            if(p.x<23 || p.x>UiWidth-23 || p.y<Header.yMax+19 || p.y>Tray.yMin-19) return;
            var size=first ? 37 : 34;
            Outline(new Rect(p.x-size/2f,p.y-size/2f,size,size),Gold);
            TextAt(new Rect(p.x-17,p.y-17,34,34),first?"1":"?",center,Gold);
        }
        void ToolCard(int i,Rect rect,bool edit) {
            if(board.Limit[i]<=0) return;
            bool active=!erasing && (int)tool==i;
            Color accent=i==0?Coral:i==1?Gold:Teal;
            if(Btn(rect,"",edit,active,false,leftButton)) Choose((Tool)i);
            if(active) Outline(rect,accent);
            Fill(new Rect(rect.x+9,rect.y+9,22,23),accent);
            TextAt(new Rect(rect.x+9,rect.y+9,22,23),(i+1).ToString(),keyText,InkDark);
            GUI.Label(new Rect(rect.x+37,rect.y+3,rect.width-69,26),Tools[i],medium);
            string count=board.Index==Free ? "∞" : board.Remaining((Tool)i).ToString();
            TextAt(new Rect(rect.xMax-31,rect.y+3,25,26),count,keyText,accent);
            string effect=i==0?"Hits next tile":i==1?"Jumps 2 tiles":"Reaches up to 3";
            TextAt(new Rect(rect.x+37,rect.y+25,rect.width-46,19),effect,small,UiQuiet);
        }
        string FailureHelp(End end) {
            switch(end) {
                case End.Empty: return "The chain stopped at ×. Add a piece there or turn the piece before it.";
                case End.Water: return "The chain fell in the channel. Route around it or jump it with a Ramp.";
                case End.Barrier: return "A brass block stopped the chain. Rotate a piece to go around it.";
                case End.Edge: return "The chain went off the mat. Rotate the piece marked × back toward the board.";
                case End.Cycle: return "The chain looped back. Turn a piece toward the bell.";
                default: return "";
            }
        }
        string Guidance() {
            if(orbiting) return "Move the mouse to orbit. Middle-click again or press Esc to build.";
            if(running) return lastFailure.HasValue ? FailureHelp(lastFailure.Value) : "Watch the chain. Ringing the bell lowers Pip’s bridge.";
            if(rescued) return "The bell rang, and Pip crossed the bridge.";
            if(!string.IsNullOrEmpty(note)) return note;
            if(lastFailure.HasValue) return FailureHelp(lastFailure.Value);
            if(erasing) return "Click a piece to remove it and return it to the tray.";
            if(ShowFirstTile) return "Click the square marked 1 to place a domino beside Start.";
            if(board.Index==0 && !testedFirstBench && board.Parts.ContainsKey(FirstPlacement))
                return "Now press Test chain to see where it stops. Rotate pieces to turn around the brass block.";
            if(board.Index==1) return "Use a Ramp to jump the blue channel. Its arrow shows the landing direction.";
            if(board.Index==2) return "Use a Fan to reach the first piece up to three squares away.";
            if(board.Index==Free) return "There’s no piece limit. Try a different route to the bell.";
            return "Follow the arrows from Start to the bell, then press Test chain.";
        }
        void OnGUI() {
            Styles();
            var previous=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(Scale,Scale,1));
            var header=Header; var tray=Tray;
            Panel(header,Gold); Panel(tray,orbiting?Gold:lastFailure.HasValue?Warning:Teal);
            var label=new Rect(24,header.y+7,header.width-162,19);
            TextAt(label,board.Index==Free?"DOMINO RESCUE   /   FREE BENCH":"DOMINO RESCUE   /   BENCH "+(board.Index+1)+" OF 3",small,Gold);
            GUI.Label(new Rect(24,header.y+24,header.width-166,36),board.Name,big);
            if(Compact)
                TextAt(new Rect(24,header.y+61,210,18),"Ring bell. Lower Pip’s bridge.",small,UiQuiet);
            else
                TextAt(new Rect(header.x+header.width*.35f,header.y+11,header.width*.42f,25),"Ring the bell to lower Pip’s bridge.",bodyText,UiPaper);

            float action=header.xMax-141;
            if(Btn(new Rect(action,header.y+13,129,39),orbiting?"Done orbiting":running?"Stop test":rescued?"Continue":"Test chain  ›",true,false,!running)) {
                if(orbiting) SetOrbit(false); else if(running) StopTest(); else if(rescued) Next(); else Test();
            }
            if(Btn(new Rect(action,header.y+55,61,18),muted?"Sound off":"Sound on")) {
                muted=!muted; if(muted) speaker.Stop(); PlayerPrefs.SetInt("DominoRescue.Mute",muted?1:0); PlayerPrefs.Save(); Play(tick,.23f);
            }

            if(Btn(new Rect(action+66,header.y+55,63,18),Screen.fullScreen?"Window":"Full screen"))
                Screen.fullScreen=!Screen.fullScreen;
            bool edit=!running && !rescued && !orbiting;
            float inner=tray.width-24;
            float x=tray.x+12;
            float cardW=(inner-16)/3;
            int traySlot=0;
            for(int i=0;i<3;i++) if(board.Limit[i]>0) {
                ToolCard(i,new Rect(x+traySlot*(cardW+8),tray.y+42,cardW,47),edit);
                traySlot++;
            }
            var hintStripe=new Rect(x,tray.y+7,inner,31);
            Fill(hintStripe,Ink(0x382b30));
            Fill(new Rect(x,tray.y+7,3,31),lastFailure.HasValue?Warning:Gold);
            TextAt(new Rect(x+9,tray.y+7,inner-16,31),Guidance(),bodyText,lastFailure.HasValue?Warning:rescued?SuccessGreen:UiPaper);
            float y=tray.y+96;
            int facing=ScreenDirection(direction);
            float bt=Compact?(inner-15)/4:86;
            if(Btn(new Rect(x,y,bt,27),"Turn "+DirGlyph[facing],edit)) Rotate();
            if(Btn(new Rect(x+bt+5,y,bt,27),erasing?"Removing":"Remove",edit,erasing)) { erasing=!erasing; note=null; }
            if(Btn(new Rect(x+2*(bt+5),y,bt,27),"Undo",edit)) Undo();
            if(Btn(new Rect(x+3*(bt+5),y,bt,27),hints?"Hide hint":"Hint",edit,hints)) Hint();
            float viewY=Compact?y+30:y;
            float viewX=tray.xMax-12-241;
            if(Btn(new Rect(viewX,viewY,74,26),orbiting?"Stop orbit":"Orbit",!running && !rescued,orbiting)) SetOrbit(!orbiting);
            if(Btn(new Rect(viewX+79,viewY,25,26),"−",!rescued && targetZoom>MinZoom+.01f)) AdjustZoom(-1);
            if(Btn(new Rect(viewX+109,viewY,25,26),"+",!rescued && targetZoom<MaxZoom-.01f)) AdjustZoom(1);
            if(Btn(new Rect(viewX+139,viewY,102,26),"Fit · "+Mathf.RoundToInt(targetZoom*100)+"%")) FitCamera();
            var controlPrompt=Compact?"Scroll: zoom   ·   Shift + drag: pan":"Scroll: zoom  ·  Shift + drag: pan";
            if(Compact || UiWidth>=940) TextAt(new Rect(x+(Compact?0:371),viewY,Compact?inner-248:inner-617,26),controlPrompt,small,UiQuiet);

            float levelX=Compact?240:header.x+header.width*.35f;
            for(int i=0;i<4;i++) { int index=i;
                float w=Compact?31:42;
                if(Btn(new Rect(levelX+i*(w+4),header.y+(Compact?58:42),w,Compact?21:24),
                    i==Free?"Free":(i+1).ToString(),i<=unlocked&&!running&&!orbiting,i==board.Index)) Open(index);
            }

            if(!rescued) {
                Marker(Pos(board.Starter)+new Vector3(0,.44f,-.31f),"START",Gold);
                Marker(Pos(board.Bell)+new Vector3(0,.43f,-.20f),"BELL",Gold);
                Marker(robot.localPosition+new Vector3(0,.87f,-.25f),"PIP",Teal);
            }
            if(edit && !panning) {
                if(hintCell.HasValue) Guide(hintCell.Value,false);
                else if(ShowFirstTile) Guide(FirstPlacement,true);
            }
            if(rescued) {
                var pane=CompletePanel;
                Fill(new Rect(0,header.yMax,UiWidth,tray.yMin-header.yMax),new Color(.10f,.06f,.08f,.72f));
                Panel(pane,Teal);
                TextAt(new Rect(pane.x+12,pane.y+21,pane.width-24,30),board.Index==Free?"FREE BENCH":"RESCUE COMPLETE",center,SuccessGreen);
                TextAt(new Rect(pane.x+12,pane.y+57,pane.width-24,49),"Pip made it home.",bigCentered(),UiPaper);
                if(Btn(new Rect(pane.x+20,pane.y+136,214,50),board.Index==2?"Open free bench":board.Index==Free?"Keep building":"Next bench  ›",true,false,true)) Next();
                if(Btn(new Rect(pane.x+246,pane.y+136,214,50),"Edit this layout")) { rescued=false; Restore(); note=null; }
            }
            GUI.matrix=previous;
        }
        GUIStyle largeCenter;
        GUIStyle bigCentered() => largeCenter ?? (largeCenter=new GUIStyle(big){alignment=TextAnchor.MiddleCenter});
    }
}
