using System;
using System.Collections.Generic;

namespace DominoRescue {
    public enum Tool { Domino, Ramp, Fan }
    public enum End { Delivered, Empty, Water, Barrier, Edge, Cycle }
    public readonly struct Cell : IEquatable<Cell> {
        public readonly int X, Z;
        public Cell(int x, int z) { X=x; Z=z; }
        public Cell Step(int dir, int n=1) { return new Cell(X + (dir==0 ? n : dir==2 ? -n : 0), Z + (dir==1 ? n : dir==3 ? -n : 0)); }
        public bool Equals(Cell other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is Cell other && Equals(other);
        public override int GetHashCode() => X * 397 ^ Z;
        public override string ToString() => $"({X}, {Z})";
    }
    public readonly struct Part {
        public readonly Tool Tool;
        public readonly int Direction;
        public Part(Tool tool, int direction) { Tool=tool; Direction=(direction%4+4)%4; }
    }
    public sealed class Run {
        public readonly List<Cell> Activated = new List<Cell>();
        public End Outcome;
        public Cell Stop;
    }
    public sealed class Board {
        public const int Width=11, Depth=8;
        public readonly int Index;
        public readonly string Name, Instruction;
        public readonly Cell Starter, Bell;
        public readonly int[] Limit;
        public readonly HashSet<Cell> Solid=new HashSet<Cell>(), Water=new HashSet<Cell>();
        public readonly Dictionary<Cell,Part> Parts=new Dictionary<Cell,Part>();
        private readonly Stack<KeyValuePair<Cell,Part?>> undo = new Stack<KeyValuePair<Cell,Part?>>();
        private static Cell At(int x,int z) => new Cell(x,z);
        public Board(int index) {
            Index=index;
            Starter=At(1,4);
            Bell=index==2 ? At(8,6) : At(9,4);
            if(index==0) {
                Name="The little bridge"; Instruction="Point each domino at the next. Route around the brass block.";
                Limit=new[]{10,0,0};
                Solid.Add(At(4,4));
            } else if(index==1) {
                Name="Mind the gap"; Instruction="A ramp jumps two squares. Aim one across the blue channel.";
                Limit=new[]{8,2,0};
                for(int z=3;z<Depth;z++) Water.Add(At(5,z));
            } else if(index==2) {
                Name="The long way home"; Instruction="A fan reaches the first piece up to three squares away.";
                Limit=new[]{8,2,2};
                for(int z=3;z<Depth;z++) Water.Add(At(5,z));
                Solid.Add(At(7,4)); Solid.Add(At(7,3)); Solid.Add(At(8,5));
            } else {
                Name="Free bench"; Instruction="Unlimited parts. Build whatever route you want, then ring the bell.";
                Limit=new[]{88,88,88};
            }
        }
        public int Remaining(Tool t) {
            int remaining=Limit[(int)t];
            foreach(var p in Parts.Values) if(p.Tool==t) remaining--;
            return remaining;
        }
        public static bool Inside(Cell c) => c.X>=0 && c.X<Width && c.Z>=0 && c.Z<Depth;
        public bool Editable(Cell c) => Inside(c) && c.Z>=3 && !c.Equals(Starter) && !c.Equals(Bell) && !Water.Contains(c) && !Solid.Contains(c);
        public bool Set(Cell c,Part part) {
            if(!Editable(c)) return false;
            bool occupied=Parts.TryGetValue(c,out var old);
            if(occupied && old.Tool==part.Tool && old.Direction==part.Direction) return false;
            if(Remaining(part.Tool)<=0 && (!occupied || old.Tool!=part.Tool)) return false;
            undo.Push(new KeyValuePair<Cell,Part?>(c, occupied ? (Part?)old : null));
            Parts[c]=part; return true;
        }
        public bool Remove(Cell c) {
            if(!Parts.TryGetValue(c,out var old)) return false;
            undo.Push(new KeyValuePair<Cell,Part?>(c,old));
            return Parts.Remove(c);
        }
        public bool Undo() {
            if(undo.Count==0) return false;
            var edit=undo.Pop();
            if(edit.Value.HasValue) Parts[edit.Key]=edit.Value.Value; else Parts.Remove(edit.Key);
            return true;
        }
        public void Clear() { Parts.Clear(); undo.Clear(); }
        public Run Trace() {
            var r=new Run();
            var seen=new HashSet<Cell>();
            var from=Starter;
            var part=new Part(Tool.Domino,0);
            while (true) {
                if(!seen.Add(from)) { r.Stop=from; r.Outcome=End.Cycle; return r; }
                r.Activated.Add(from);
                int distance=part.Tool==Tool.Domino ? 1 : part.Tool==Tool.Ramp ? 2 : 3;
                for(int n=1;n<=distance;n++) {
                    var next=from.Step(part.Direction,n);
                    r.Stop=next;
                    if(!Inside(next) || next.Z<3) { r.Outcome=End.Edge; return r; }
                    if(Solid.Contains(next)) { r.Outcome=End.Barrier; return r; }
                    if(part.Tool==Tool.Ramp && n==1) continue;
                    // Air can cross water. A falling domino or launched ball cannot land in it.
                    if(Water.Contains(next)) {
                        if(part.Tool==Tool.Fan && n<distance) continue;
                        r.Outcome=End.Water; return r;
                    }
                    if(next.Equals(Bell)) { r.Outcome=End.Delivered; return r; }
                    if(next.Equals(Starter)) { r.Outcome=End.Cycle; return r; }
                    if(Parts.TryGetValue(next,out var found)) { from=next; part=found; break; }
                    if(n==distance) { r.Outcome=End.Empty; return r; }
                }
            }
        }
        // Author reference solutions, exposed one tile at a time through the Hint control.
        public static (Cell,Part)[] Solution(int index, bool alternate=false) {
            (Cell,Part) D(int x,int z,int face=0,Tool t=Tool.Domino)=>(At(x,z),new Part(t,face));
            if(index==0) return new[]{D(2,4),D(3,4,1),D(3,5),D(4,5),D(5,5),D(6,5,3),D(6,4),D(7,4),D(8,4)};
            if(index==1) return new[]{D(2,4),D(3,4),D(4,4,0,Tool.Ramp),D(6,4),D(7,4),D(8,4)};
            if(index==2 && alternate) return new[]{D(2,4,1),D(2,5),D(3,5),D(4,5,0,Tool.Ramp),D(6,5,1,Tool.Fan),D(6,6),D(7,6)};
            if(index==2) return new[]{D(2,4),D(3,4),D(4,4,0,Tool.Ramp),D(6,4,1,Tool.Fan),D(6,6),D(7,6)};
            return new[]{D(2,4),D(3,4),D(4,4),D(5,4),D(6,4),D(7,4),D(8,4)};
        }
    }
}
