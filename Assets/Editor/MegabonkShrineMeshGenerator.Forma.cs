using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class MegabonkShrineMeshGenerator
{
    // Forma exports convex faces in Z-up space. Object prefix tN selects an atlas tile.
    private static Mesh ReadForma(string name)
    {
        var source = new List<Vector3>();
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        int tile = 0;
        float Number(string value) => float.Parse(value, CultureInfo.InvariantCulture);
        foreach (string line in File.ReadLines($"{Output}/Source/{name}.obj.txt"))
        {
            string[] data = line.Split(' ');
            if (data[0] == "o") tile = int.Parse(data[1].Split('_')[0].Substring(1));
            if (data[0] == "v") source.Add(new Vector3(Number(data[1]),Number(data[3]),-Number(data[2])));
            if (data[0] != "f") continue;
            int start = vertices.Count;
            for(int i=1;i<data.Length;i++) vertices.Add(source[int.Parse(data[i])-1]);
            var origin = vertices[start];
            var right = (vertices[start+1]-origin).normalized;
            var normal = Vector3.Cross(right,vertices[start+2]-origin).normalized;
            // Keep only the exposed face of each embedded rune stroke.
            if (tile == 6 && Vector3.Dot(normal,new Vector3(origin.x,0,origin.z)) < .18f)
            {
                vertices.RemoveRange(start,vertices.Count-start);
                continue;
            }
            var up = Vector3.Cross(normal,right);
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            for(int i=start;i<vertices.Count;i++)
            {
                var delta=vertices[i]-origin;
                var p=new Vector2(Vector3.Dot(delta,right),Vector3.Dot(delta,up));
                min=Vector2.Min(min,p); max=Vector2.Max(max,p);
                uv.Add(p);
                if(i<start+2) continue;
                indices.Add(start); indices.Add(i-1); indices.Add(i);
            }
            for(int i=start;i<vertices.Count;i++)
            {
                Vector2 p = new(Mathf.InverseLerp(min.x,max.x,uv[i].x),Mathf.InverseLerp(min.y,max.y,uv[i].y));
                uv[i]=(new Vector2(tile%4,tile/4)*TileSize+Vector2.one*.55f+p*30.9f)/AtlasSize;
            }
        }
        var mesh=new Mesh();
        mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals();
        return mesh;
    }

    private static void BuildSuccShrine()
    {
        var root = new GameObject("SuccShrine");
        try
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")) {enableInstancing=true};
            mat.SetTexture("_BaseMap",SaveAsset(BuildAtlas(4,false),"SuccShrine_Albedo"));
            mat.SetFloat("_Smoothness",.16f);
            AddRenderer(root,SaveAsset(ReadForma("Succ"),"SuccShrine_Mesh"),SaveMaterial(mat,"SuccShrine"));
            var field = new GameObject("Magnetic field");
            field.transform.SetParent(root.transform,false);
            var fx = new Material(Shader.Find("Survivor/Shrines/Magnetic Field")) {enableInstancing=true};
            var view = AddRenderer(field,SaveAsset(MagneticField(),"SuccShrine_Field"),SaveMaterial(fx,"SuccShrine_Field"));
            view.shadowCastingMode=ShadowCastingMode.Off;
            view.receiveShadows=false;
            if (!PrefabUtility.SaveAsPrefabAsset(root,$"{Output}/SuccShrine.prefab"))
                throw new System.InvalidOperationException("Could not save SuccShrine.prefab.");
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static Mesh MagneticField()
    {
        var points = new List<Vector3>();
        var data = new List<Vector4>();
        var tris = new List<int>();
        void Strip(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int mode, float phase)
        {
            int j=points.Count;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            data.Add(new(-1,-1,mode,phase)); data.Add(new(1,-1,mode,phase));
            data.Add(new(1,1,mode,phase)); data.Add(new(-1,1,mode,phase));
            tris.Add(j); tris.Add(j+1); tris.Add(j+2);
            tris.Add(j); tris.Add(j+2); tris.Add(j+3);
        }
        Vector3 Radial(int i) => Quaternion.Euler(0,18*i,0)*Vector3.right;
        for(int i=0;i<20;i++)
        {
            var a=Radial(i); var b=Radial(i+1);
            var center=Vector3.up*.27f;
            Strip(center+a*.74f,center+a*.85f,center+b*.85f,center+b*.74f,0,0);
            var p=a*.79f+Vector3.up*(.395f+.065f*Mathf.Sin(i*2.4f));
            Strip(p,p,p,p,3+i%2,i*1.57f);
        }
        for(int k=1;k<=2;k++)
        {
            Vector3 Arc(int i) => new((i-7)*.05f,1.346f+(k==1?1:-1)*(.065f*Mathf.Sin(i*.45f)+.026f*Mathf.Sin(i*2.7f)),0);
            var w=Vector3.up*.043f;
            for(int i=0;i<14;i++) Strip(Arc(i)-w,Arc(i)+w,Arc(i+1)+w,Arc(i+1)-w,k,0);
        }
        var mesh=new Mesh();
        mesh.SetVertices(points); mesh.SetUVs(0,data); mesh.SetTriangles(tris,0);
        mesh.bounds=new Bounds(Vector3.up*.8f,new Vector3(2,1.8f,2));
        return mesh;
    }
}
