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
            bool wasFixed,bool wasDirty)
        {
            var next=image.Paint(path,radius,rgb,out var area);
            var delta=new byte[area.Width*area.Height*3];
            int pos=0;
            bool changed=false;
            for (int y=area.Y;y<area.Y+area.Height;y++)
            {
                int i=(y*image.Width+area.X)*4;
                for (int x=0;x<area.Width;x++,i+=4)
                    for (int c=0;c<3;c++)
                    {
                        byte d=(byte)(image._pixels[i+c]^next._pixels[i+c]);
                        delta[pos++]=d;
                        changed|=d!=0;
                    }
            }
            if (!changed) return null;
            CheckSource(id,image);
            _redo.RemoveAll(s=>s.Id==id);
            _undo.Add(new(id,area,delta,wasFixed,wasDirty));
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

        public Change? Restore(int id,PreviewTexture image,bool redo=false)
        {
            CheckSource(id,image);
            var source=redo ? _redo : _undo;
            int index=source.FindLastIndex(s=>s.Id==id);
            if (index<0) return null;
            var stroke=source[index];
            var area=stroke.Area;
            var next=new PreviewTexture(image.Width,image.Height);
            image._pixels.CopyTo(next._pixels,0);
            int pos=0;
            for (int y=area.Y;y<area.Y+area.Height;y++)
            {
                int i=(y*image.Width+area.X)*4;
                for (int x=0;x<area.Width;x++,i+=4)
                    for (int c=0;c<3;c++) next._pixels[i+c]^=stroke.Delta[pos++];
            }
            source.RemoveAt(index);
            (redo ? _undo : _redo).Add(stroke);
            _heads[id]=new(next);
            return new(next,area,redo || stroke.WasFixed,redo || stroke.WasDirty);
        }
    }
}
