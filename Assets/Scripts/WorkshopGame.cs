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
        static readonly Color InkDark=Ink(0x101e24), UiPaper=Ink(0xfff3d9), UiQuiet=Ink(0xc9d9d6);
        static readonly Color SuccessGreen=Ink(0xb4ead2), Warning=Ink(0xffb297);
        static readonly Color Cream=Ink(0xffe9c4), Coral=Ink(0xed6954), Gold=Ink(0xf7ba54), Teal=Ink(0x4dbfae),
            Navy=Ink(0x14272a), Brass=Ink(0xc59349), Wood=Ink(0xab6441), Blue=Ink(0x2b7088);
        static readonly string[] Tools={"Domino","Ramp","Fan"};
        static readonly string[] ToolEffect={"Hits the next square","Jumps exactly 2 squares","Hits the first piece within 3"};
        static readonly string[] Dir={"RIGHT","UP","LEFT","DOWN"};
        static readonly string[] DirGlyph={"→","↑","←","↓"};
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
        static readonly Rect Header=new Rect(24,17,1232,104), Tray=new Rect(24,554,1232,150);
        static readonly Rect CompletePanel=new Rect(354,228,572,224);
        static readonly Cell FirstPlacement=new Cell(2,4);
        bool ShowFirstTile => board.Index==0 && !testedFirstBench && board.Parts.Count==0 && !hints;
        bool OnControls() => !new Rect(0,0,1280,720).Contains(UiMouse) || Header.Contains(UiMouse) || Tray.Contains(UiMouse) ||
            (rescued && CompletePanel.Contains(UiMouse));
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
                    if(Input.GetMouseButtonDown(1) || (erasing && Input.GetMouseButtonDown(0))) Remove(hover.Value);
                    else if(Input.GetMouseButtonDown(0)) Put(hover.Value);
                }
            }
            if(Input.GetKeyDown(KeyCode.Space) && !running && !rescued) Test();
            if(Input.GetKeyDown(KeyCode.Escape)) {
                if(running) StopTest();
                else if(erasing) erasing=false;
            }
            if(rescued && Input.GetKeyDown(KeyCode.Return)) Next();
            cursor.gameObject.SetActive(hover.HasValue);
            if(hover.HasValue) {
                cursor.position=Pos(hover.Value);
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
            var v=view.WorldToScreenPoint(p);
            return new Vector2((v.x-Left)/Scale,(Screen.height-v.y-Top)/Scale);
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
                note=$"Place a {Tools[(int)step.Item2.Tool].ToLowerInvariant()} pointing {DirGlyph[step.Item2.Direction]} on the marked square.";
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
                        pulse.position=Vector3.Lerp(a,b,f)+Vector3.up*(.25f+Mathf.Sin(f*Mathf.PI)*(part.Tool==Tool.Ramp?.74f:.09f));
                        if(part.Tool==Tool.Fan) body.Find("Fan rotor").Rotate(24,0,0);
                        yield return null;
                    }
                    Destroy(pulse.gameObject);
                }
            }
            if(solution.Outcome!=End.Delivered) {
                var stop=Board.Inside(solution.Stop) ? solution.Stop : solution.Activated[solution.Activated.Count-1];
                slip.position=Pos(stop)+Vector3.up*(board.Solid.Contains(stop)?.50f:.085f);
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
            dark=Swatch(InkDark); control=Swatch(Ink(0x20383e)); selected=Swatch(Ink(0x365b58));
            dim=Swatch(Ink(0x1a2a30)); ivory=Swatch(Color.white); pale=Swatch(Ink(0xf6d383));
            big=new GUIStyle(GUI.skin.label){fontSize=32,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft};
            small=new GUIStyle(GUI.skin.label){fontSize=15,alignment=TextAnchor.MiddleLeft};
            bodyText=new GUIStyle(small){fontSize=19};
            medium=new GUIStyle(small){fontSize=21,fontStyle=FontStyle.Bold};
            center=new GUIStyle(medium){alignment=TextAnchor.MiddleCenter};
            keyText=new GUIStyle(small){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
            foreach(var st in new[]{big,small,bodyText,medium,center,keyText}) {
                st.normal.textColor=UiPaper;
                st.padding=new RectOffset(0,0,0,0);
            }
            button=new GUIStyle(GUI.skin.button){fontSize=17,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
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
            var badge=new Rect(p.x-width*.5f,p.y-27,width,23);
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
            Fill(new Rect(rect.x+11,rect.y+10,24,23),accent);
            TextAt(new Rect(rect.x+11,rect.y+10,24,23),(i+1).ToString(),keyText,InkDark);
            GUI.Label(new Rect(rect.x+45,rect.y+6,86,27),Tools[i],medium);
            string count=board.Index==Free ? "∞" : board.Remaining((Tool)i).ToString();
            TextAt(new Rect(rect.x+rect.width-59,rect.y+9,55,23),count+" left",small,UiQuiet);
            TextAt(new Rect(rect.x+12,rect.y+39,rect.width-24,25),ToolEffect[i],small,UiQuiet);
        }
        string FailureHelp(End end) {
            switch(end) {
                case End.Empty: return "The chain hit an empty square. Add a piece at the ×, or rotate the last piece.";
                case End.Water: return "The chain fell in the channel. Route around it or jump it with a Ramp.";
                case End.Barrier: return "A brass block stopped the chain. Rotate a piece to go around it.";
                case End.Edge: return "The chain went off the mat. Rotate the piece marked × back toward the board.";
                case End.Cycle: return "The chain looped back. Turn a piece toward the bell.";
                default: return "";
            }
        }
        string Guidance() {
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
            GUI.matrix=Matrix4x4.TRS(new Vector3(Left,Top,0),Quaternion.identity,new Vector3(Scale,Scale,1));
            Panel(Header,Gold); Panel(Tray,lastFailure.HasValue ? Warning : Teal);
            TextAt(new Rect(44,27,350,23),"DOMINO RESCUE  /  WORKSHOP",small,Gold);
            GUI.Label(new Rect(44,52,367,52),board.Name,big);
            TextAt(new Rect(422,33,500,27),"Ring the bell to lower Pip’s bridge.",medium,UiPaper);
            for(int i=0;i<4;i++) {
                int index=i;
                string label=i==Free ? "Free bench" : "Bench "+(i+1);
                if(i>unlocked) label=i==Free ? "Free · locked" : (i+1)+" · locked";
                if(Btn(new Rect(422+i*116,70,108,33),label,i<=unlocked && !running,i==board.Index)) Open(index);
            }
            if(Btn(new Rect(906,52,112,46),muted?"Sound off":"Sound on")) {
                muted=!muted; if(muted) speaker.Stop(); PlayerPrefs.SetInt("DominoRescue.Mute",muted?1:0); PlayerPrefs.Save(); Play(tick,.23f);
            }
            if(Btn(new Rect(1030,39,204,59),running?"Stop test":rescued?"Continue":"Test chain  ›",true,false,!running)) {
                if(running) StopTest(); else if(rescued) Next(); else Test();
            }

            bool edit=!running && !rescued;
            TextAt(new Rect(44,564,1185,32),Guidance(),bodyText,lastFailure.HasValue?Warning:rescued?SuccessGreen:UiPaper);
            int traySlot=0;
            for(int i=0;i<3;i++) if(board.Limit[i]>0) {
                ToolCard(i,new Rect(44+traySlot*221,601,211,68),edit);
                traySlot++;
            }
            if(Btn(new Rect(718,601,147,42),"Rotate "+DirGlyph[direction]+"  ·  R",edit)) Rotate();
            if(Btn(new Rect(874,601,113,42),erasing?"Removing":"Remove",edit,erasing)) { erasing=!erasing; note=null; }
            if(Btn(new Rect(996,601,102,42),"Undo  ·  Z",edit)) Undo();
            if(Btn(new Rect(1107,601,127,42),hints?"Hide hint":"Hint  ·  H",edit,hints)) Hint();
            TextAt(new Rect(718,646,516,30),erasing?"Select a piece on the board.":"Arrow: "+Dir[direction]+"   /   click a square to place or replace.",small,UiQuiet);
            TextAt(new Rect(44,676,1180,20),"SPACE  Test chain     /     RIGHT-CLICK  Remove a piece",small,UiQuiet);
            if(!rescued) {
                Marker(Pos(board.Starter)+new Vector3(0,.24f,-.35f),"START",Gold);
                Marker(Pos(board.Bell)+new Vector3(0,.27f,-.27f),"BELL",Gold);
                Marker(robot.position+new Vector3(0,.79f,-.25f),"PIP",Teal);
            }
            if(edit) {
                if(hintCell.HasValue) Guide(hintCell.Value,false);
                else if(ShowFirstTile) Guide(FirstPlacement,true);
            }
            if(rescued) {
                Fill(new Rect(0,121,1280,433),new Color(.02f,.06f,.07f,.64f));
                Panel(CompletePanel,Teal);
                TextAt(new Rect(378,249,524,33),board.Index==Free?"FREE BENCH":"RESCUE COMPLETE",center,SuccessGreen);
                TextAt(new Rect(378,293,524,49),"Pip made it home.",bigCentered(),UiPaper);
                if(Btn(new Rect(379,374,258,49),board.Index>=2 && board.Index<Free?"Open free bench":board.Index==Free?"Keep building":"Next bench  ›",true,false,true)) Next();
                if(Btn(new Rect(646,374,254,49),"Edit this layout")) { rescued=false; Restore(); note=null; }
            }
            GUI.matrix=previous;
        }
        GUIStyle largeCenter;
        GUIStyle bigCentered() => largeCenter ?? (largeCenter=new GUIStyle(big){alignment=TextAnchor.MiddleCenter});
    }
}
