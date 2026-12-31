using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    internal enum Element { Vertex, Edge, Face }
    internal Element Mode3D { get; private set; }
    internal HashSet<int> Faces { get; } = [];
    internal HashSet<MeshEdge> Edges { get; } = [];

    internal void ClearElements()
    {
        Faces.Clear();
        Edges.Clear();
        Vertices.Clear();
        InvalidateVisual();
    }

    internal void SelectMode(Element mode)
    {
        EndRigTool();
        ClearElements();
        Mode3D = mode;
        Focus();
    }

    internal void SelectFaces(Geoset mesh, int[] faces, bool toggle = false)
    {
        EndRigTool();
        if (!VertexMode) SetVertexMode(true);
        if (!toggle || Mode3D != Element.Face) SelectMode(Element.Face);
        if (toggle && faces.All(Faces.Contains)) Faces.ExceptWith(faces);
        else Faces.UnionWith(faces);
        CollectVertices(mesh);
        InvalidateVisual();
    }

    internal void SelectEdges(Geoset mesh, HashSet<MeshEdge> edges)
    {
        SelectMode(Element.Edge);
        Edges.UnionWith(edges);
        CollectVertices(mesh);
    }

    internal void StepSelection(Geoset mesh, bool grow)
    {
        EndRigTool();
        switch (Mode3D)
        {
            case Element.Vertex:
                var vertices = MeshSelection.StepVertices(mesh, Vertices, grow);
                Vertices.Clear();
                Vertices.UnionWith(vertices);
                break;
            case Element.Edge:
                SelectEdges(mesh, MeshSelection.StepEdges(mesh, Edges, grow));
                break;
            case Element.Face:
                SelectFaces(mesh, MeshSelection.StepFaces(mesh, Faces, grow).ToArray());
                break;
        }
        InvalidateVisual();
    }

    internal void SelectEverything(Geoset mesh, bool linkedOnly = false)
    {
        var linked = linkedOnly ? MeshIslands.LinkedVertices(mesh, Vertices).ToHashSet() : null;
        var t = mesh.Indices.Span;
        if (Mode3D == Element.Vertex) Vertices.UnionWith(linked ?? Enumerable.Range(0,mesh.Positions.Length));
        else
        {
            for (int i = 0; i < t.Length; i += 3)
            {
                if (linked != null && !linked.Contains(t[i])) continue;
                if (Mode3D == Element.Face) Faces.Add(i/3);
                else
                {
                    Edges.Add(new(t[i],t[i+1]));
                    Edges.Add(new(t[i+1],t[i+2]));
                    Edges.Add(new(t[i+2],t[i]));
                }
            }
            CollectVertices(mesh);
        }
    }

    internal int[] AdjacentFaces(Geoset mesh)
    {
        var t = mesh.Indices.Span;
        List<int> result = [];
        for (int i = 0; i < t.Length; i += 3)
            if (Edges.Contains(new(t[i],t[i+1])) || Edges.Contains(new(t[i+1],t[i+2])) ||
                Edges.Contains(new(t[i+2],t[i]))) result.Add(i/3);
        return result.ToArray();
    }

    private void CollectVertices(Geoset mesh)
    {
        Vertices.Clear();
        foreach (var e in Edges) { Vertices.Add(e.A); Vertices.Add(e.B); }
        foreach (int f in Faces)
            for (int i = 0; i < 3; i++) Vertices.Add(mesh.Indices.Span[f*3+i]);
    }

    private void PickElements(Geoset mesh, Vector3[] points, Point[] screen, Point start, Point end, bool box)
    {
        Vector2 cursor = new(end.X,end.Y);
        bool Inside(Vector2 p) => p.X >= Math.Min(start.X,end.X) && p.X <= Math.Max(start.X,end.X)
            && p.Y >= Math.Min(start.Y,end.Y) && p.Y <= Math.Max(start.Y,end.Y);
        Vector2 Pos(int i) => new(screen[i].X,screen[i].Y);
        var rotation = CameraRotation;
        var lens = Lens;
        float Depth(int i) => lens.Project(Vector3.Transform(points[i],rotation)).Y;
        float best = 49, nearest = float.PositiveInfinity;
        MeshEdge? edge = null;
        int face = -1;
        void Consider(int a, int b)
        {
            var u = Pos(a);
            var d = Pos(b)-u;
            if (box)
            {
                if (Inside(u+d*.5f)) Edges.Add(new(a,b));
                return;
            }
            float t = Math.Clamp(Vector2.Dot(cursor-u,d)/Math.Max(.0001f,d.LengthSquared()),0,1);
            float dist = Vector2.DistanceSquared(cursor,u+d*t);
            if (dist > best) return;
            float depth = Depth(a)*(1-t) + Depth(b)*t;
            if (dist == best && depth >= nearest) return;
            best = dist;
            nearest = depth;
            edge = new MeshEdge(a,b);
        }
        static float Cross(Vector2 a, Vector2 b) => a.X*b.Y - a.Y*b.X;
        var indices = mesh.Indices.Span;
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i+1], c = indices[i+2];
            if (Mode3D == Element.Edge)
            {
                Consider(a,b); Consider(b,c); Consider(c,a);
                continue;
            }
            if (box)
            {
                if (Inside((Pos(a)+Pos(b)+Pos(c))/3)) Faces.Add(i/3);
                continue;
            }
            var u = Pos(b)-Pos(a);
            var v = Pos(c)-Pos(a);
            var w = cursor-Pos(a);
            float det = Cross(u,v);
            if (Math.Abs(det) < .0001f) continue;
            float x = Cross(w,v)/det, y = Cross(u,w)/det;
            if (x < 0 || y < 0 || x+y > 1) continue;
            float depth = Depth(a)*(1-x-y) + Depth(b)*x + Depth(c)*y;
            if (depth >= nearest) continue;
            nearest = depth;
            face = i/3;
        }
        if (face >= 0 && !Faces.Add(face)) Faces.Remove(face);
        if (edge is { } hit && !Edges.Add(hit)) Edges.Remove(hit);
        CollectVertices(mesh);
    }

    internal static void DrawEdges(Graphics g, ReadOnlySpan<Point> points, HashSet<MeshEdge> edges, float width)
    {
        if (edges.Count == 0) return;
        Span<Point> lines = stackalloc Point[256];
        int i = 0;
        var color = new Color(255,185,65);
        foreach (var edge in edges)
        {
            lines[i++] = points[edge.A];
            lines[i++] = points[edge.B];
            if (i != lines.Length) continue;
            g.DrawLines(lines, color, width);
            i = 0;
        }
        if (i > 0) g.DrawLines(lines[..i], color, width);
    }

    private void DrawElements(Graphics g, Point[] screen)
    {
        var selected = new Color(255,185,65);
        DrawEdges(g, screen, Edges, 3);
        Span<Point> tri = stackalloc Point[3];
        foreach (int f in Faces)
        {
            for (int j = 0; j < 3; j++) tri[j] = screen[_selection!.Indices.Span[f*3+j]];
            g.FillPolygon(tri,new Color(106,255,164,45));
            for (int j = 0; j < 3; j++) g.DrawLine(tri[j],tri[(j+1)%3],selected,2);
        }
    }
}
