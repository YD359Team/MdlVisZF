using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class PreviewTexture
{
    // One history per scene. A patch stores the reversible RGB difference.
    // The paint tool locks alpha, including transparent team-colour masks.
    public sealed class PaintHistory
    {
        public sealed record Change(PreviewTexture Image, PaintArea Area, bool Fixed, bool Dirty);
        private sealed record Stroke(int Id, PaintArea Area, byte[] Delta, bool WasFixed, bool WasDirty);
        private readonly List<Stroke> _undo=[];
        private readonly List<Stroke> _redo=[];
        private readonly Dictionary<int,WeakReference<PreviewTexture>> _heads=[];
        public int Bytes => _undo.Sum(s=>s.Delta.Length)+_redo.Sum(s=>s.Delta.Length);
        public int Count => _undo.Count+_redo.Count;

        // Only a modal editor may reuse its private copy. Snapshots returned
        // by the ordinary Paint/Restore API remain independent.
        public sealed class Session : IDisposable
        {
            private readonly PaintHistory _history;
            private readonly int _id;
            private PreviewTexture? _working;
            private bool _closed;

            internal Session(PaintHistory history,int id) => (_history,_id)=(history,id);

            public Change? Paint(PreviewTexture image,IReadOnlyList<Vector2> path,int radius,uint rgb,
                bool wasFixed,bool wasDirty)
            {
                ObjectDisposedException.ThrowIf(_closed,this);
                var result=_history.PaintCore(_id,image,path,radius,rgb,wasFixed,wasDirty,_working);
                if (result!=null) _working=result.Image;
                return result;
            }

            public Change? Restore(PreviewTexture image,bool redo=false)
            {
                ObjectDisposedException.ThrowIf(_closed,this);
                var result=_history.RestoreCore(_id,image,redo,_working);
                if (result!=null) _working=result.Image;
                return result;
            }

            public void Dispose()
            {
                _working=null;
                _closed=true;
            }
        }

        public Session OpenSession(int id)=>new(this,id);

        public void Clear()
        {
            _heads.Clear();
            _undo.Clear();
            _redo.Clear();
        }

        public void Forget(int id)
        {
            _heads.Remove(id);
            _undo.RemoveAll(s=>s.Id==id);
            _redo.RemoveAll(s=>s.Id==id);
        }

        public void ForgetFrom(int first)
        {
            foreach (int id in _heads.Keys.Where(id=>id>=first).ToArray()) Forget(id);
        }

        // A newly resolved archive entry can occupy the same slot after an undo.
        private void CheckSource(int id,PreviewTexture image)
        {
            if (_heads.TryGetValue(id,out var head) && (!head.TryGetTarget(out var current) || current!=image))
                Forget(id);
        }

        public bool CanRestore(int id,PreviewTexture image,bool redo=false)
        {
            CheckSource(id,image);
            return (redo ? _redo : _undo).Any(s=>s.Id==id);
        }

        public Change? Paint(int id,PreviewTexture image,IReadOnlyList<Vector2> path,int radius,uint rgb,
            bool wasFixed,bool wasDirty) => PaintCore(id,image,path,radius,rgb,wasFixed,wasDirty,null);

        private Change? PaintCore(int id,PreviewTexture image,IReadOnlyList<Vector2> path,int radius,uint rgb,
            bool wasFixed,bool wasDirty,PreviewTexture? working)
        {
            if (path.Count is <1 or >8192) throw new ArgumentOutOfRangeException(nameof(path));
            var points=path as Vector2[] ?? path.ToArray();
            var area=image.VisitStroke(points,radius,rgb,null);
            var delta=new byte[area.Width*area.Height*3];
            bool changed=false;
            image.VisitStroke(points,radius,rgb,(x,y,width)=>{
                int i=(y*image.Width+x)*4;
                int pos=((y-area.Y)*area.Width+x-area.X)*3;
                for (int j=0;j<width;j++,i+=4)
                {
                    // A pixel may be stamped more than once. Always compare
                    // against the still-unmodified source, even on overlaps.
                    byte r=(byte)(image._pixels[i]^(rgb>>16));
                    byte g=(byte)(image._pixels[i+1]^(rgb>>8));
                    byte b=(byte)(image._pixels[i+2]^rgb);
                    delta[pos++]=r;
                    delta[pos++]=g;
                    delta[pos++]=b;
                    changed|=(r|g|b)!=0;
                }
            });
            if (!changed) return null;
            CheckSource(id,image);
            var stroke=new Stroke(id,area,delta,wasFixed,wasDirty);
            var next=Apply(image,stroke,working);
            _redo.RemoveAll(s=>s.Id==id);
            _undo.Add(stroke);
            _heads[id]=new(next);
            // Oldest redo is furthest away. Removing it never breaks a chain.
            while (Count>64 || Bytes>32*1024*1024)
            {
                var entries=_redo.Count>0 ? _redo : _undo;
                int removed=entries[0].Id;
                entries.RemoveAt(0);
                if (!_undo.Any(s=>s.Id==removed) && !_redo.Any(s=>s.Id==removed)) _heads.Remove(removed);
            }
            return new(next,area,true,true);
        }

        public Change? Restore(int id,PreviewTexture image,bool redo=false) => RestoreCore(id,image,redo,null);

        private Change? RestoreCore(int id,PreviewTexture image,bool redo,PreviewTexture? working)
        {
            CheckSource(id,image);
            var source=redo ? _redo : _undo;
            int index=source.FindLastIndex(s=>s.Id==id);
            if (index<0) return null;
            var stroke=source[index];
            var next=Apply(image,stroke,working);
            source.RemoveAt(index);
            (redo ? _undo : _redo).Add(stroke);
            _heads[id]=new(next);
            return new(next,stroke.Area,redo || stroke.WasFixed,redo || stroke.WasDirty);
        }

        private static PreviewTexture Apply(PreviewTexture image,Stroke stroke,PreviewTexture? working)
        {
            var next=ReferenceEquals(working,image) ? image : image.CopyPixels();
            var area=stroke.Area;
            int pos=0;
            for (int y=area.Y;y<area.Y+area.Height;y++)
            {
                int i=(y*image.Width+area.X)*4;
                for (int x=0;x<area.Width;x++,i+=4)
                    for (int c=0;c<3;c++) next._pixels[i+c]^=stroke.Delta[pos++];
            }
            next.LastChange=area;
            next.Revision++;
            return next;
        }
    }
}
