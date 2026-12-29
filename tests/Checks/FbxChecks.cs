using System.IO.Compression;
using System.Numerics;
using MdlVisZF.Core;

internal static class FbxChecks
{
    public static void Skin(byte[] model,int firstBone)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(model);
        writer.Write("BONE"u8);
        writer.Write(208);
        foreach (int id in new[]{firstBone,2})
        {
            writer.Write(96); writer.Write(new byte[80]); writer.Write(id); writer.Write(-1);
            writer.Write(256); writer.Write(-1); writer.Write(-1);
        }
        var doc=new ModelDocument(stream);
        var data=doc.ExportRiggedFbx();
        if (data.AsSpan().IndexOf(BitConverter.GetBytes(1d/3))<0 ||
            data.AsSpan().IndexOf(BitConverter.GetBytes(2d/3))<0 ||
            !doc.ExportGeometry().SequenceEqual(stream.ToArray()))
            throw new Exception("FBX skin normalization or source preservation failed.");
    }

    private static void BlenderRig()
    {
        // Blender 4.3.2, translated armature, rotated child, 8 control points / 24 split vertices.
        using var reader=new StreamReader(typeof(FbxChecks).Assembly.GetManifestResourceStream("Checks.Fixtures.BlenderRig.base64")!);
        using var gzip=new GZipStream(new MemoryStream(Convert.FromBase64String(reader.ReadToEnd())),CompressionMode.Decompress);
        using var input=new MemoryStream();
        gzip.CopyTo(input);
        input.Position=0;
        var bytes=ModelDocument.FromRiggedFbx(input);
        using var file=new MemoryStream(bytes);
        var index=MdxIndex.Read(file);
        if (index.Version!=1100 || ModelAssets.Read(file,index).Warning!=null) throw new Exception("Invalid skin material.");
        var doc=new ModelDocument(file);
        var root=doc.Motion.Nodes.Single(n=>n.Name=="Root");
        var arm=doc.Motion.Nodes.Single(n=>n.Name=="Arm");
        var tip=doc.Motion.Nodes.Single(n=>n.Name=="Arm_end");
        if (tip.Parent!=arm.Id || Vector3.Distance(tip.Pivot,new(3,3,5))>.001f)
            throw new Exception($"Blender terminal bone {tip.Pivot}.");
        if (arm.Parent!=root.Id || Vector3.Distance(root.Pivot,new(2,3,3))>.001f ||
            Vector3.Distance(arm.Pivot,new(2,3,4))>.001f) throw new Exception("FBX rest pose.");
        var m=doc.Meshes.Single();
        if (!m.HasSkin || m.Positions.Length!=24 || Vector3.Distance(doc.Position(0),new(2,3,4))>.001f)
            throw new Exception("FBX skinned geometry.");
        for (int i=0;i<m.Positions.Length;i++)
        {
            float weight=m.Positions.Span[i].Z>4 ? 191f/255 : 0;
            if (Math.Abs(m.Weight(i,arm.Id)-weight)>.0001f || Math.Abs(m.Weight(i,root.Id)-(1-weight))>.0001f)
                throw new Exception($"FBX vertex {i} lost weights on split.");
        }
        doc.BindVertices(0,[0],arm.Id);
        if (new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0].Weight(0,arm.Id)!=1)
            throw new Exception("Imported SKIN edit lost.");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(bytes)) throw new Exception("Imported SKIN undo failed.");
        int clip=doc.AddClip("Stand",1000);
        doc.SetKey(arm.Id,PoseChannel.Move,clip,500,new Vector4(4,0,0,0));
        var animated=new ModelDocument(new MemoryStream(doc.ExportGeometry()));
        var pose=animated.Motion.Pose(clip,500);
        var mesh=animated.Meshes.Single();
        for (int i=0;i<mesh.Positions.Length;i++)
        {
            var p=mesh.Positions.Span[i];
            var expected=p+Vector3.UnitX*(p.Z>4 ? 4*191f/255 : 0);
            if (Vector3.Distance(mesh.Deform(i,p,pose),expected)>.001f) throw new Exception("Imported skin pose.");
        }
        Console.WriteLine("Blender FBX import, seam weights, terminal pivot, editing and animated MDX reload passed.");
    }

    private static void BlenderActions()
    {
        // Blender 4.3.2 at 24 fps. Frames 1..25, armature at (2,3,3), child tilted 45 degrees.
        using var reader=new StreamReader(typeof(FbxChecks).Assembly.GetManifestResourceStream("Checks.Fixtures.BlenderActions.base64")!);
        using var gzip=new GZipStream(new MemoryStream(Convert.FromBase64String(reader.ReadToEnd())),CompressionMode.Decompress);
        using var input=new MemoryStream();
        gzip.CopyTo(input);
        input.Position=0;
        var doc=new ModelDocument(new MemoryStream(ModelDocument.FromAnimatedFbx(input)));
        var motion=doc.Motion;
        var names=motion.Clips.Select(c=>c.Name).ToList();
        if (names.Count!=2 || !names.Contains("Strike") || !names.Contains("Walk") || motion.Clips.Any(c=>c.End-c.Start!=1000))
            throw new Exception("FBX clip boundaries: "+string.Join(",",motion.Clips));
        int root=motion.Nodes.Single(b=>b.Name=="Root").Id;
        int arm=motion.Nodes.Single(b=>b.Name=="Arm").Id;
        int walk=names.IndexOf("Walk"),strike=names.IndexOf("Strike");
        var pose=motion.Pose(walk,500,false);
        if (Vector3.Distance(pose[root].Translation,Vector3.UnitX)>.001f ||
            Vector3.Distance(pose[arm].Translation,Vector3.UnitX)>.001f)
            throw new Exception($"Root displacement {pose[root]} / {pose[arm]}");
        var hit=motion.Pose(strike,500,false)[arm];
        if (Vector3.Distance(hit.Translation,new(1.207107f,1.87868f,-1.207107f))>.001f ||
            Vector3.Distance(Vector3.TransformNormal(Vector3.UnitX,hit),new(.853553f,.5f,.146447f))>.001f)
            throw new Exception($"Blender rotation mismatch: {hit}");
        var exported=doc.ExportAnimatedFbx();
        if (Environment.GetEnvironmentVariable("MDLVIS_ACTION_FIXTURE") is { Length:>0 } path)
        {
            using var fixture=new FileStream(path,FileMode.CreateNew);
            fixture.Write(exported);
        }
        var roundTrip=new ModelDocument(new MemoryStream(ModelDocument.FromAnimatedFbx(new MemoryStream(exported))));
        if (!roundTrip.Motion.Clips.SequenceEqual(motion.Clips) ||
            Vector3.Distance(roundTrip.Motion.Pose(strike,500)[arm].Translation,hit.Translation)>.002f)
            throw new Exception("FBX action round trip failed.");
        var broken=exported.ToArray();
        int keyTimes=broken.AsSpan().IndexOf("KeyTimel"u8);
        if (keyTimes<0) throw new Exception("FBX curve time array missing.");
        // The writer uses raw int64 arrays. Duplicate the first timestamp.
        broken.AsSpan(keyTimes+20,8).CopyTo(broken.AsSpan(keyTimes+28,8));
        try { ModelDocument.FromAnimatedFbx(new MemoryStream(broken)); throw new Exception("Duplicate FBX time accepted."); }
        catch (InvalidDataException) { }
        if (ModelDocument.FromRiggedFbx(new MemoryStream(broken)).AsSpan().IndexOf("SEQS"u8)>=0)
            throw new Exception("Rest import read the animation.");
        var target=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        // Blender 4.3.2 armature only, no bind pose. Root moves two units in one second.
        using var march=new StreamReader(typeof(FbxChecks).Assembly.GetManifestResourceStream("Checks.Fixtures.BlenderMarch.base64")!);
        using var packed=new GZipStream(new MemoryStream(Convert.FromBase64String(march.ReadToEnd())),CompressionMode.Decompress);
        using var armature=new MemoryStream();
        packed.CopyTo(armature);
        armature.Position=0;
        var clips=ModelDocument.ReadFbxClips(armature);
        if (clips.Clips.Single().Name!="March" || Vector3.Distance(clips.Nodes.Single().Pivot,new(2,3,4))>.001f ||
            Vector3.Distance(clips.Pose(0,500)[0].Translation,Vector3.UnitX)>.001f)
            throw new Exception($"Armature-only FBX mismatch: {clips.Clips[0].Name}, {clips.Nodes[0].Pivot}, {clips.Pose(0,500)[0].Translation}");
        var skinned=ModelDocument.ReadFbxClips(new MemoryStream(exported));
        if (!skinned.Clips.SequenceEqual(motion.Clips)) throw new Exception("Missing FBX actions");
        var imported=target.ImportBoneClip(clips,0,"March");
        if (Math.Abs(target.Motion.Pose(imported.Clip,500)[0].M41-1)>.001f) throw new Exception("FBX retarget");
        target.Undo();
        if (target.HasEdits) throw new Exception("FBX retarget undo");
        Console.WriteLine("Blender Walk and Strike, child rest rotation and clip transfer passed.");
    }

    public static void Run()
    {
        var cube=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        byte[] tga=[0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,32,40,12,34,56,255];
        var pixel=PreviewTexture.Read(new MemoryStream(tga));
        var textured=cube.ExportFbx(new Dictionary<int,PreviewTexture>{{0,pixel}});
        var seen=new Dictionary<int,PreviewTexture>();
        var mappedDoc=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(new MemoryStream(textured),seen)));
        if (seen.Count!=1 || !seen[1].Pixels.Span.SequenceEqual(pixel.Pixels.Span) ||
            mappedDoc.Meshes[0].MaterialId!=1 || mappedDoc.ReadLayers(1).Single().Texture.Path!=@"Textures\Texture-T1.blp")
            throw new Exception("FBX embedded PNG binding failed");
        // Blender 4.3.2 plane, one Principled BSDF and a 1x1 red PNG, Path Mode Copy + Embed.
        using (var fixture=new StreamReader(typeof(FbxChecks).Assembly.GetManifestResourceStream("Checks.Fixtures.BlenderDiffuse.base64")!))
        using (var compressed=new GZipStream(new MemoryStream(Convert.FromBase64String(fixture.ReadToEnd())),CompressionMode.Decompress))
        using (var plane=new MemoryStream())
        {
            compressed.CopyTo(plane);
            plane.Position=0;
            var imported=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(plane,seen)));
            if (seen.Count!=1 || !seen[1].Pixels.Span.SequenceEqual(new byte[]{255,0,0,255}) ||
                imported.Meshes.Single().MaterialId!=1)
                throw new Exception("Blender embedded diffuse map missing");
        }
        BlenderRig();
        BlenderActions();
        // Blender 4.3.2 factory cube at (2,3,4), mesh only, default axes/units, no baking.
        using var reader=new StreamReader(typeof(FbxChecks).Assembly.GetManifestResourceStream("Checks.Fixtures.BlenderCube.base64")!);
        using var gzip=new GZipStream(new MemoryStream(Convert.FromBase64String(reader.ReadToEnd())),CompressionMode.Decompress);
        using var input=new MemoryStream();
        gzip.CopyTo(input);
        input.Position=0;
        var doc=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(input)));
        static void Check(ModelDocument doc)
        {
            var mesh=doc.Meshes.Single();
            if (mesh.Indices.Length!=36 || mesh.Positions.Length!=24 || mesh.UV.ToArray().Distinct().Count()<6)
                throw new Exception($"FBX seams {mesh.Positions.Length} / {mesh.Indices.Length}");
            foreach (var p in mesh.Positions.Span)
                if (Vector3.Distance(Vector3.Abs(p-new Vector3(2,3,4)),Vector3.One)>.001f)
                    throw new Exception($"FBX transform {p}");
        }
        Check(doc);
        var result=doc.ExportFbx();
        var reload=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(new MemoryStream(result))));
        Check(reload);
        if (!doc.Meshes[0].UV.Span.SequenceEqual(reload.Meshes[0].UV.Span)) throw new Exception("FBX UV mismatch.");
        var scene=new ModelDocument(new MemoryStream(StarterModel.Empty()));
        scene.AddPrimitive(Primitive.Cube);
        scene.AddPrimitive(Primitive.Plane);
        scene.Translate(1,new Vector3(37,-28,15));
        var exchange=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(new MemoryStream(scene.ExportFbx()))));
        if (exchange.Meshes.Count!=2 || exchange.Position(1)!=scene.Position(1) || exchange.Meshes[1].Indices.Length!=6)
            throw new Exception("FBX object separation or rest offset lost.");
        var rig=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        rig.BindVertices(0,[0],0,50);
        var spin=new ModelDocument(new MemoryStream(ModelDocument.FromAnimatedFbx(new MemoryStream(rig.ExportAnimatedFbx()))));
        for (int ms=0;ms<=1600;ms+=100)
        {
            Vector3 Point(MdxMotion m)=>Vector3.Transform(Vector3.UnitX,m.Pose(1,ms,false)[1]);
            if (Vector3.Distance(Point(spin.Motion),Point(rig.Motion))>.002f) throw new Exception($"Full turn at {ms} ms.");
        }
        var rigBytes=rig.ExportRiggedFbx();
        var restored=new ModelDocument(new MemoryStream(ModelDocument.FromRiggedFbx(new MemoryStream(rigBytes))));
        if (restored.Motion.Nodes.Count!=2 || Math.Abs(restored.Meshes[0].Weight(0,0)-.5f)>.003f)
            throw new Exception("Classic to FBX to SKIN failed.");
        try { ModelDocument.FromRiggedFbx(new MemoryStream(result)); throw new Exception("Static FBX accepted as rig."); }
        catch (InvalidDataException) { }
        if (Environment.GetEnvironmentVariable("MDLVIS_RIG_FIXTURE") is { Length:>0 } path)
        {
            using var fixture=new FileStream(path,FileMode.CreateNew);
            fixture.Write(rigBytes);
        }
        if (rigBytes.AsSpan().IndexOf("TransformLink"u8)<0 ||
            rigBytes.AsSpan().IndexOf("BindPose"u8)<0 || rig.ExportFbx().AsSpan().IndexOf("BindPose"u8)>=0)
            throw new Exception("FBX skeleton mode failed.");
        Array.Fill(result,(byte)255,27,4);
        try { ModelDocument.FromFbx(new MemoryStream(result)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid FBX offset accepted.");
    }
}
