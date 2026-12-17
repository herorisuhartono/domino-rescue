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
        Transform scenery, kit, robot, bridge, bell, cursor, starter, slip;
        readonly Dictionary<Cell,Transform> placed = new Dictionary<Cell,Transform>();
        readonly Dictionary<Color,Material> pigments = new Dictionary<Color,Material>();
        Shader paint;
        AudioSource speaker;
        AudioClip tick, thunk, chime, whoosh;
        Tool tool;
        int direction, unlocked;
        bool running, rescued, muted, hints;
        Cell? hover, hintCell;
        string note;
        GUIStyle big, small, medium, button, center;
        Texture2D dark, control, selected, dim, ivory;
        static readonly Color Cream=Ink(0xffe9c4), Coral=Ink(0xed6954), Gold=Ink(0xf7ba54), Teal=Ink(0x4dbfae),
            Navy=Ink(0x14272a), Brass=Ink(0xc59349), Wood=Ink(0xab6441), Blue=Ink(0x2b7088);
        static readonly string[] Tools={"DOMINO","RAMP","FAN"};
        static readonly string[] Dir={"RIGHT","AWAY","LEFT","TOWARD"};
        static readonly string[] Fail={"Rescued!","The chain stopped on an empty square.","The chain landed in the channel.","A brass block stopped the chain.","The chain went off the work area.","The chain looped back."};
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
            QualitySettings.vSyncCount=0; Application.targetFrameRate=60;
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
            paint=Resources.Load<Shader>("WorkshopLit");
            if(!paint) paint=Shader.Find("Diffuse");
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=Ink(0xa1adb4);
            var sun=new GameObject("Window light").AddComponent<Light>();
            sun.type=LightType.Directional; sun.color=Ink(0xffd7a2); sun.intensity=1.05f; sun.shadows=LightShadows.Soft;
            sun.transform.rotation=Quaternion.Euler(50,-28,0);
            QualitySettings.shadowDistance=25; QualitySettings.shadowResolution=ShadowResolution.Medium;
            var fill=new GameObject("Bench fill").AddComponent<Light>();
            fill.type=LightType.Directional; fill.color=Ink(0x92c9ff); fill.intensity=.29f; fill.transform.rotation=Quaternion.Euler(40,150,0);
            view=new GameObject("Bench camera").AddComponent<Camera>();
            view.orthographic=true; view.clearFlags=CameraClearFlags.SolidColor; view.backgroundColor=Ink(0x1e1c22);
            view.transform.SetPositionAndRotation(new Vector3(0,12,-10),Quaternion.LookRotation(new Vector3(0,-12,10.6f)));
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
            hover=null; hintCell=null;
            note=board.Instruction;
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
            Arrow(cursor,Cream,.035f);
            cursor.gameObject.SetActive(false);
            slip=Group("Chain stop marker",scenery,Vector3.zero);
            Box("Failed step",slip,0,.04f,0,.55f,.075f,.11f,Coral).localRotation=Quaternion.Euler(0,45,0);
            Box("Failed step",slip,0,.04f,0,.55f,.075f,.11f,Coral).localRotation=Quaternion.Euler(0,-45,0);
            slip.gameObject.SetActive(false);
            RenderParts();
        }
        void BuildBench() {
            Box("Maple bench",scenery,0,-.54f,0,12.85f,.48f,9.1f,Wood);
            Box("Front lip",scenery,0,-.35f,-4.46f,12.9f,.32f,.28f,Ink(0xcf8851));
            for(int i=0;i<4;i++) {
                Box("End grain",scenery,0,-.48f-i*.058f,-4.565f,12.28f,.018f,.015f,i%2==0 ? Ink(0x8c5038) : Ink(0xdd9964));
                Disk("Bench screw",scenery,(i%2==0?-1:1)*6f,-.278f,(i<2?-1:1)*3.99f,.22f,.023f,.22f,Brass);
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
                Box("Painted domino",body,-.13f,.34f,0,.24f,.68f,.53f,main);
                for(int i=-1;i<=1;i++) Orb("Painted dot",body,-.002f,.48f,i*.135f,.021f,.07f,.07f,Cream);
                Orb("Painted dot",body,-.002f,.22f,0,.021f,.08f,.08f,Cream);
                Box("Divider",body,-.002f,.34f,0,.025f,.03f,.43f,Cream);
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
        float Scale => Mathf.Min(Screen.width/1280f,Screen.height/720f);
        float Left => (Screen.width-1280*Scale)*.5f;
        float Top => (Screen.height-720*Scale)*.5f;
        Vector2 UiMouse => new Vector2((Input.mousePosition.x-Left)/Scale,(Screen.height-Input.mousePosition.y-Top)/Scale);
        static readonly Rect Header=new Rect(23,22,1234,88), Tray=new Rect(23,586,1234,111);
        bool OnControls() => Header.Contains(UiMouse) || Tray.Contains(UiMouse) || (rescued && new Rect(379,234,522,211).Contains(UiMouse));
        void Update() {
            view.orthographicSize=Mathf.Max(5.9f,10.05f/Mathf.Max(.45f,view.aspect));
            hover=null;
            if(!running && !rescued && !OnControls()) {
                Ray ray=view.ScreenPointToRay(Input.mousePosition);
                var plane=new Plane(Vector3.up,Vector3.zero);
                if(plane.Raycast(ray,out float distance)) {
                    var p=ray.GetPoint(distance);
                    var cell=new Cell(Mathf.FloorToInt(p.x+5.5f),Mathf.FloorToInt(p.z+4));
                    if(board.Editable(cell)) hover=cell;
                }
            }
            if(!running && !rescued) {
                if(Input.GetKeyDown(KeyCode.Alpha1)) Choose(Tool.Domino);
                if(Input.GetKeyDown(KeyCode.Alpha2)) Choose(Tool.Ramp);
                if(Input.GetKeyDown(KeyCode.Alpha3)) Choose(Tool.Fan);
                if(Input.GetKeyDown(KeyCode.R)) Rotate();
                if(Input.GetKeyDown(KeyCode.Z)) Undo();
                if(Input.GetKeyDown(KeyCode.H)) Hint();
                if(hover.HasValue) {
                    if(Input.GetMouseButtonDown(0)) Put(hover.Value);
                    if(Input.GetMouseButtonDown(1)) {
                        if(board.Remove(hover.Value)) { Play(tick,.27f); Updated(); }
                    }
                }
            }
            if(Input.GetKeyDown(KeyCode.Space) && !running && !rescued) Test();
            if(Input.GetKeyDown(KeyCode.Escape) && running) StopTest();
            if(rescued && Input.GetKeyDown(KeyCode.Return)) Next();
            cursor.gameObject.SetActive(hover.HasValue);
            if(hover.HasValue) {
                cursor.position=Pos(hover.Value);
                cursor.rotation=Quaternion.Euler(0,-90*direction,0);
            }
            if(!running && !rescued) robot.localPosition=Home+Vector3.up*(.024f+.024f*Mathf.Sin(Time.unscaledTime*4));
        }
        void Choose(Tool t) {
            if(board.Limit[(int)t]<=0) return;
            tool=t; Play(tick,.18f);
        }
        void Put(Cell c) {
            if(board.Set(c,new Part(tool,direction))) { Play(tick,.43f); Updated(); }
            else if(board.Remaining(tool)==0) note="Tool tray is empty. Remove a piece to get it back.";
        }
        void Rotate() { direction=(direction+1)%4; Play(tick,.2f); }
        void Updated() {
            hintCell=null; note=board.Instruction;
            if(hints) FindHint();
            RenderParts(); slip.gameObject.SetActive(false);
        }
        void RenderParts() {
            foreach(var t in placed.Values) Destroy(t.gameObject);
            placed.Clear();
            foreach(var p in board.Parts) placed.Add(p.Key,BuildPart(kit,p.Key,p.Value));
        }
        void Undo() { if(board.Undo()) { Updated(); Play(tick,.24f); } }
        Vector2 ScreenPoint(Vector3 p) {
            var v=view.WorldToScreenPoint(p);
            return new Vector2((v.x-Left)/Scale,(Screen.height-v.y-Top)/Scale);
        }
        void Hint() {
            hints=!hints;
            hintCell=null;
            if(!hints) { note=board.Instruction; return; }
            FindHint();
        }
        void FindHint() {
            foreach(var step in Board.Solution(board.Index)) {
                if(board.Parts.TryGetValue(step.Item1,out var current) && current.Tool==step.Item2.Tool && current.Direction==step.Item2.Direction) continue;
                hintCell=step.Item1;
                note=$"Try {Tools[(int)step.Item2.Tool].ToLowerInvariant()} pointing {Dir[step.Item2.Direction].ToLowerInvariant()} on the marked square.";
                return;
            }
            note="The guide route is ready. Press Test Run.";
        }
        void Test() {
            if(running || rescued) return;
            hintCell=null; slip.gameObject.SetActive(false);
            note="Testing the chain…"; running=true;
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
            Restore(); note="Run stopped. Your layout is still here.";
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
                        pulse.position=Vector3.Lerp(a,b,f)+Vector3.up*(.25f+Mathf.Sin(f*Mathf.PI)*(part.Tool==Tool.Ramp?.74f:.09f));
                        if(part.Tool==Tool.Fan) body.Find("Fan rotor").Rotate(24,0,0);
                        yield return null;
                    }
                    Destroy(pulse.gameObject);
                }
            }
            if(solution.Outcome!=End.Delivered) {
                if(Board.Inside(solution.Stop)) { slip.position=Pos(solution.Stop)+Vector3.up*.045f; slip.gameObject.SetActive(true); }
                note=Fail[(int)solution.Outcome];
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
            Play(chime,.45f); running=false; rescued=true; note="Pip made it home.";
        }
        void Next() {
            if(board.Index < Free) Open(board.Index+1);
            else { rescued=false; Restore(); note=board.Instruction; }
        }
        Texture2D Swatch(Color c) {
            var tex=new Texture2D(1,1,TextureFormat.RGBA32,false);
            tex.SetPixel(0,0,c); tex.Apply();
            return tex;
        }
        void Styles() {
            if(big!=null) return;
            dark=Swatch(Ink(0x14292a)); control=Swatch(Ink(0x25534d)); selected=Swatch(Ink(0x885529)); dim=Swatch(Ink(0x273837)); ivory=Swatch(Cream);
            big=new GUIStyle(GUI.skin.label){fontSize=30,fontStyle=FontStyle.Bold};
            small=new GUIStyle(GUI.skin.label){fontSize=15};
            medium=new GUIStyle(GUI.skin.label){fontSize=19,fontStyle=FontStyle.Bold};
            center=new GUIStyle(medium){alignment=TextAnchor.MiddleCenter};
            foreach(var s in new[]{big,small,medium,center}) s.normal.textColor=Cream;
            button=new GUIStyle(GUI.skin.button){fontSize=17,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
            button.normal.textColor=Cream; button.hover.textColor=Color.white;
            button.normal.background=control; button.hover.background=selected; button.active.background=selected;
            button.onNormal.background=selected; button.onHover.background=selected;
        }
        bool Btn(Rect rect,string caption,bool enabled=true,bool lit=false) {
            var normal=button.normal.background;
            button.normal.background=!enabled ? dim : lit ? selected : control;
            var old=GUI.enabled;
            GUI.enabled=enabled && old;
            bool clicked=GUI.Button(rect,caption,button);
            GUI.enabled=old; button.normal.background=normal;
            return clicked;
        }
        void Panel(Rect area) {
            GUI.DrawTexture(area,dark);
            GUI.color=Gold;
            GUI.DrawTexture(new Rect(area.x,area.y,area.width,2),ivory);
            GUI.color=Color.white;
        }
        void Marker(Cell cell,string label) {
            var p=ScreenPoint(Pos(cell)+new Vector3(0,.055f,-.38f));
            GUI.DrawTexture(new Rect(p.x-24,p.y-9,48,18),dark);
            GUI.Label(new Rect(p.x-22,p.y-11,46,22),label,small);
        }
        void OnGUI() {
            Styles();
            var previous=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(new Vector3(Left,Top,0),Quaternion.identity,new Vector3(Scale,Scale,1));
            Panel(Header); Panel(Tray);
            GUI.Label(new Rect(41,30,460,27),"WORKBENCH  /  DOMINO RESCUE",small);
            GUI.Label(new Rect(40,54,473,48),board.Name,big);
            for(int i=0;i<4;i++) {
                int index=i;
                if(Btn(new Rect(500+i*113,44,106,43),i==Free?"FREE BENCH":"BENCH "+(i+1),i<=unlocked && !running,i==board.Index)) Open(index);
            }
            if(Btn(new Rect(976,44,92,43),muted?"MUTED":"SOUND")) {
                muted=!muted; if(muted) speaker.Stop(); PlayerPrefs.SetInt("DominoRescue.Mute",muted?1:0); PlayerPrefs.Save(); Play(tick,.23f);
            }
            if(Btn(new Rect(1080,44,157,43),running?"STOP":rescued?"NEXT":"TEST RUN",true,!running)) {
                if(running) StopTest(); else if(rescued) Next(); else Test();
            }
            GUI.Label(new Rect(42,593,1190,32),note,medium);
            for(int i=0;i<3;i++) {
                int remaining=board.Remaining((Tool)i);
                string count=board.Index==Free ? "∞" : remaining.ToString();
                if(Btn(new Rect(42+i*151,631,143,34),$"{i+1}  {Tools[i]}  /  {count}",!running&&!rescued&&board.Limit[i]>0,(int)tool==i)) Choose((Tool)i);
            }
            if(Btn(new Rect(509,631,160,34),"R  "+Dir[direction],!running&&!rescued)) Rotate();
            if(Btn(new Rect(678,631,108,34),"Z  UNDO",!running&&!rescued)) Undo();
            if(Btn(new Rect(795,631,100,34),"H  HINT",!running&&!rescued,hints)) Hint();
            if(Btn(new Rect(905,631,116,34),"CLEAR",!running&&!rescued&&board.Parts.Count>0)) { board.Clear(); Updated(); }
            if(Btn(new Rect(1030,631,205,34),"RESET RUN",!running)) {
                rescued=false; slip.gameObject.SetActive(false); Restore(); note=board.Instruction;
            }
            GUI.Label(new Rect(42,667,1190,24),"CLICK  Place or replace     /     RIGHT-CLICK  Remove     /     SPACE  Test     /     ESC  Stop",small);
            if(!running && !rescued) {
                Marker(board.Starter,"START");
                Marker(board.Bell,"BELL");
            }
            if(hintCell.HasValue && !running && !rescued) {
                var h=ScreenPoint(Pos(hintCell.Value)+Vector3.up*.04f);
                GUI.color=Gold; GUI.Box(new Rect(h.x-18,h.y-18,36,36),""); GUI.color=Color.white;
                GUI.Label(new Rect(h.x-12,h.y-19,24,37),"?",center);
            }
            if(rescued) {
                Panel(new Rect(379,234,522,211));
                GUI.Label(new Rect(399,246,482,40),board.Index>=2?"WORKBENCH COMPLETE":"RESCUE COMPLETE",center);
                GUI.Label(new Rect(399,294,482,38),"Pip made it home.",center);
                if(Btn(new Rect(412,365,217,49),board.Index>=2?"FREE BENCH":"NEXT BENCH",true,true)) Next();
                if(Btn(new Rect(641,365,217,49),"REPLAY THIS BENCH")) { rescued=false; Restore(); note=board.Instruction; }
            }
            GUI.matrix=previous;
        }
    }
}
