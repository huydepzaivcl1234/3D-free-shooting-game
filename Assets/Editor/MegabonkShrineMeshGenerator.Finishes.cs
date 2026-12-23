using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

// Editor-only. Split faces get individual charts. Paint is evaluated in model
// space so features cross the old UV seams without a triplanar shader at runtime.
public static partial class MegabonkShrineMeshGenerator
{
    const int Sheet = 256;
    const string SkullFolder = "Assets/GameData/Monsters/GodBoss";

    [MenuItem("Tools/Survivor/Bake shrine finishes")]
    public static void BakeFinishes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException();
        for (int id = 0; id <= ShrineNames.Length; ++id) BakeTripo(id);
    }

    public static void BakeGreed() => BakeTripo(1);

    // Each mask follows the new UVs. The renderer, feedback property blocks and
    // child ring/aura stay on the original prefab with the original shader.
    static void BakeTripo(int id)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException();
        bool boss = id == ShrineNames.Length;
        string name = boss ? "WoodSkullShrine" : ShrineNames[id];
        string folder = boss ? SkullFolder : Output;
        string source = (boss ? "Boss" : name.Replace("Shrine","")) + "Tripo";
        string path = Output + "/Source/" + source;
        int budget = new[] {600,778,764,746,792}[id];
        var mesh = AssetDatabase.LoadAllAssetsAtPath(path+".fbx").OfType<Mesh>().Single();
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(path+".png");
        if (mesh.subMeshCount != 1 || mesh.GetIndexCount(0) != budget*3 ||
            atlas.width != Sheet || atlas.height != Sheet || atlas.mipmapCount != 1 ||
            atlas.filterMode != FilterMode.Point)
            throw new InvalidOperationException("Check import settings for "+source+" or triangle budget.");

        var pixels = new Color32[Sheet*Sheet];
        var raw = new Texture2D(2,2,TextureFormat.RGBA32,false);
        try
        {
            if (!raw.LoadImage(System.IO.File.ReadAllBytes(path+".png")))
                throw new InvalidOperationException("Cannot read atlas for "+source+"");
            for (int y=0; y<Sheet; y++)
            for (int x=0; x<Sheet; x++)
            {
                var c = raw.GetPixelBilinear((x+.5f)/Sheet,(y+.5f)/Sheet);
                float red = c.r - Max(c.g,c.b);
                pixels[y*Sheet+x] = id switch
                {
                    0 => Pigment(0x22efff)*InverseLerp(.12f,.52f,Min(c.g,c.b)-c.r)*InverseLerp(.55f,.95f,c.b),
                    1 => new Color(.93f,.06f,.012f)*SmoothStep(0,1,InverseLerp(.34f,.85f,red)),
                    2 => Pigment(0xbc61ff)*InverseLerp(.58f,.93f,c.b)*InverseLerp(.05f,.24f,c.b-c.g),
                    3 => Pigment(0x980914)*(.22f*InverseLerp(.24f,.48f,red)),
                    4 => Pigment(0xe41339)*(.54f*InverseLerp(.25f,.65f,c.r-c.g)*InverseLerp(.02f,.19f,c.b-c.g)),
                    _ => Color.black
                };
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(raw); }

        if (id == 3) PaintOffering(mesh, pixels);
        var mat = new Material(AssetDatabase.LoadAssetAtPath<Material>(folder+"/"+name+".mat"))
            {enableInstancing=true};
        mat.SetTexture("_BaseMap",atlas);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex",atlas);
        mat.SetFloat("_Smoothness",.055f);
        mat.SetColor("_EmissionColor",Color.white*(id==1?3.1f:1.7f));
        mat.EnableKeyword("_EMISSION");
        mat.SetTexture("_EmissionMap",FinishTexture(pixels,source+"_Light"));
        var material = SaveMaterial(mat,source+"_Finish");
        using (var edit = new PrefabUtility.EditPrefabContentsScope(folder+"/"+name+".prefab"))
        {
            edit.prefabContentsRoot.GetComponent<MeshFilter>().sharedMesh = mesh;
            edit.prefabContentsRoot.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
        AssetDatabase.SaveAssets();
    }

    // The new bowl is cut from the same stone as the statue. Its pool needs a
    // spatial mask, since a red-channel threshold would pick up the robe instead.
    static void PaintOffering(Mesh mesh, Color32[] mask)
    {
        var v = mesh.vertices;
        var uv = mesh.uv;
        var t = mesh.triangles;
        for (int i=0; i<t.Length; i+=3)
        {
            var a=v[t[i]]; var b=v[t[i+1]]; var c=v[t[i+2]];
            if (Min(a.y,Min(b.y,c.y))>.52f || Max(a.z,Max(b.z,c.z))<.28f) continue;
            var u=uv[t[i]]*Sheet;
            var d=uv[t[i+1]]*Sheet-u;
            var e=uv[t[i+2]]*Sheet-u;
            float det=d.x*e.y-d.y*e.x;
            if (Abs(det)<.00001f) continue;
            var lo=Vector2.Min(u,Vector2.Min(u+d,u+e));
            var hi=Vector2.Max(u,Vector2.Max(u+d,u+e));
            for (int y=Max(0,FloorToInt(lo.y)); y<Min(Sheet,CeilToInt(hi.y)); y++)
            for (int x=Max(0,FloorToInt(lo.x)); x<Min(Sheet,CeilToInt(hi.x)); x++)
            {
                var q=new Vector2(x+.5f,y+.5f)-u;
                float s=(q.x*e.y-q.y*e.x)/det, r=(d.x*q.y-d.y*q.x)/det;
                if (s<0 || r<0 || s+r>1) continue;
                var p=a+s*(b-a)+r*(c-a);
                if (p.y>.45f && p.y<.51f && new Vector2(p.x,(p.z-.38f)*1.48f).sqrMagnitude<.016f)
                    mask[y*Sheet+x]=Pigment(0x940515)*.24f;
            }
        }
    }

    static Texture2D FinishTexture(Color32[] pixels, string name)
    {
        var tex = new Texture2D(Sheet,Sheet,TextureFormat.RGB24,false,false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };
        tex.SetPixels32(pixels);
        tex.Apply(false,true);
        return SaveAsset(tex,name);
    }

    sealed class Chart
    {
        public int tile, x, y, width, height;
        public Vector3 origin, u, v;
        public Vector2 span;
        public Vector3 normal,center;
        public float area;
        public float[] ao;
        public int[] indices;
        public Vector2 Project(Vector3 p) => new(Vector3.Dot(p-origin,u),Vector3.Dot(p-origin,v));
    }

    static void Unfold(Mesh mesh,int id,Color32[] paint,Color32[] light)
    {
        var pos=mesh.vertices;
        var uv=mesh.uv;
        var tris=mesh.triangles;
        var links=Enumerable.Range(0,pos.Length).ToArray();
        int Root(int i) { while(links[i]!=i) i=links[i]; return i; }
        for(int i=0;i<tris.Length;i+=3)
        {
            links[Root(tris[i])]=Root(tris[i+1]);
            links[Root(tris[i+2])]=Root(tris[i+1]);
        }
        var charts=Enumerable.Range(0,pos.Length).GroupBy(Root).Select(group=>
        {
            var c=new Chart { indices=group.ToArray() };
            c.tile=(int)uv[group.First()].x;
            // Use the longest edge and the most distant point from that line as a local basis.
            c.origin=pos[group.First()];
            var edges=group.Select(i=>pos[i]-c.origin).ToArray();
            c.u=edges.OrderByDescending(e=>e.sqrMagnitude).First().normalized;
            var normal=edges.Select(e=>Vector3.Cross(c.u,e)).OrderByDescending(n=>n.sqrMagnitude).First().normalized;
            // Keep transverse inlays level, including on the tapered columns.
            var axis=Abs(normal.y)>.985f ? Vector3.forward : Vector3.up;
            c.u=Vector3.Cross(axis,normal).normalized;
            c.v=Vector3.Cross(normal,c.u);
            var points=group.Select(i=>c.Project(pos[i])).ToArray();
            var lo=points.Aggregate(Vector2.Min);
            c.span=points.Aggregate(Vector2.Max)-lo;
            c.origin+=lo.x*c.u+lo.y*c.v;
            return c;
        }).ToArray();

        Shade(charts,pos);
        int density=128;
        while (!Pack(charts,density))
        {
            density-=2;
            if(density<10) throw new InvalidOperationException("Atlas full");
        }
        foreach(var c in charts)
        {
            foreach(int i in c.indices)
            {
                var a=c.Project(pos[i]);
                uv[i]=new Vector2(c.x+1.5f+Clamp01(a.x/Max(.00001f,c.span.x))*(c.width-3),
                                 c.y+1.5f+Clamp01(a.y/Max(.00001f,c.span.y))*(c.height-3))/Sheet;
            }
            for(int y=0;y<c.height;y++)
            for(int x=0;x<c.width;x++)
            {
                var p=c.origin+c.u*(c.span.x*Clamp01((x-1f)/(c.width-3)))+c.v*(c.span.y*Clamp01((y-1f)/(c.height-3)));
                int k=(y+c.y)*Sheet+x+c.x;
                paint[k]=Finish(id,c,pos,p,out var glow);
                light[k]=glow;
            }
        }
        mesh.uv=uv;
    }

    static bool Pack(Chart[] charts,int density)
    {
        var top=new int[Sheet];
        foreach(var c in charts.OrderByDescending(c=>c.span.y).ThenByDescending(c=>c.span.x))
        {
            c.width=Max(4,CeilToInt(3+c.span.x*density));
            c.height=Max(4,CeilToInt(3+c.span.y*density));
            c.y=Sheet;
            for(int x=0;x<=Sheet-c.width;x++)
            {
                int y=0;
                for(int dx=0;dx<c.width;dx++) y=Max(y,top[x+dx]);
                if(y<c.y){ c.x=x; c.y=y; }
            }
            if(c.y+c.height>Sheet)return false;
            for(int dx=0;dx<c.width;dx++)top[c.x+dx]=c.y+c.height;
        }
        return true;
    }

    static Color Pigment(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
    // Approximate each neighbouring polygon as a disk. Bake the vertex occlusion
    // into the diffuse atlas so the existing URP material needs no extra sampler.
    static void Shade(Chart[] charts,Vector3[] p)
    {
        foreach(var c in charts)
        {
            foreach(int i in c.indices)c.center+=p[i]/c.indices.Length;
            for(int i=0;i<c.indices.Length;i++)
                c.normal+=Vector3.Cross(p[c.indices[i]]-c.center,p[c.indices[(i+1)%c.indices.Length]]-c.center);
            c.area=c.normal.magnitude*.5f;
            c.normal.Normalize();
        }
        foreach(var c in charts)
        {
            c.ao=new float[c.indices.Length];
            for(int i=0;i<c.indices.Length;i++)
            {
                var v=p[c.indices[i]];
                float shade=0;
                foreach(var other in charts)
                {
                    if(other==c)continue;
                    var d=other.center-v;
                    float r=d.sqrMagnitude;
                    if(r>.16f || r<.000001f)continue;
                    shade+=Max(0,Vector3.Dot(d,c.normal))*Max(0,-Vector3.Dot(d,other.normal))
                        *other.area/(r*(PI*r+other.area));
                }
                c.ao[i]=1-Min(.46f,shade*.55f);
            }
        }
    }

    static readonly string[] Chips={
        ".....++....#.............",
        "....--.....##+...........",
        ".............#.+.....--..",
        ".+...........#......-....",
        "..........+...##.........",
        "....--.........#...++....",
        "....-...........#........",
        ".........++.....#........",
        "..+..............-.......",
        ".......---...............",
        ".................++......",
        "........................."
    };

    static Color Finish(int id,Chart c,Vector3[] vertices,Vector3 p,out Color glow)
    {
        float ao=0,weight=0,dist=10;
        for(int i=0;i<c.indices.Length;i++)
        {
            var a=vertices[c.indices[i]];
            var edge=vertices[c.indices[(i+1)%c.indices.Length]]-a;
            float w=1/((a-p).sqrMagnitude+.0002f);
            ao+=w*c.ao[i];weight+=w;
            dist=Min(dist,(p-a-edge*Clamp01(Vector3.Dot(p-a,edge)/Max(1e-9f,edge.sqrMagnitude))).magnitude);
        }
        float value=ao/weight*Lerp(.56f,1,SmoothStep(0,1,p.y*6));
        int x=FloorToInt(52*(Abs(c.normal.x)>.72f?p.z:p.x))+500;
        int y=FloorToInt(52*(Abs(c.normal.y)>.8f?p.z:p.y))+500;
        var s=(Skin)c.tile;
        int tone=s switch {
            Skin.Rock=>id==3?0xb6a897:0x93948c,Skin.Slate=>id==0?0x657887:0x666968,
            Skin.Moss=>0x83877c,Skin.Oak or Skin.Beam=>0x805039,Skin.Bone or Skin.Skull=>0xd3bf99,
            Skin.Horn=>0xa68a62,Skin.Iron=>0x514a50,Skin.Brass or Skin.Trim=>0xc39258,
            Skin.Rivet=>0x956444,Skin.Linen=>0xd0c0a6,Skin.Fold=>0xb7aa97,Skin.Red=>0x842c39,
            Skin.Wine=>0x641729,Skin.Black=>0x1b1519,Skin.RuneBed=>0x233946,Skin.Gem=>id==2?0x8345bf:0xa4143e,
            Skin.Violet=>0x6d4386,Skin.Steel=>0x8799b0,Skin.Edge=>0xe4f3fc,Skin.Rope=>0xc5a06e,
            Skin.Blade=>0xa6a3aa,Skin.Crack=>0x433458,_=>0xffffff
        };
        glow=Color.black;
        if(s==Skin.Glow || s==Skin.Gem)
        {
            glow=Pigment(id switch {0=>0x22efff,1=>0xff1707,2=>0xbc61ff,3=>0x940515,_=>0xe41339});
            if(s==Skin.Gem && id==3)glow=Pigment(0x980914);
            if(s==Skin.Gem)glow*=.18f+.36f*Max(0,c.normal.y);
            if(id==3)glow*=.24f;
            if(s==Skin.Glow)return glow;
        }
        if(s is Skin.Slate or Skin.Rock or Skin.Moss or Skin.Linen or Skin.Bone or Skin.Skull or Skin.Fold or Skin.Crack)
        {
            char mark=Chips[y%12][(x+7*(y/12))%25];
            bool stone=s is Skin.Rock or Skin.Moss or Skin.Slate;
            value*=mark switch {'#' when stone=>.69f,'+'=>1.079f,'-'=>.91f,_=>1};
            if(s==Skin.Crack && mark=='#')glow=Pigment(0x944af9);
            if(stone && p.y<.46f && (x+3*(x/7))%19<5 && (y+2*(x/2))%13<4)tone=0x758345;
            if(stone && p.y<.289f && (x+2*(y/4))%16==0)value*=.48f;
        }
        if(s is Skin.Beam or Skin.Oak or Skin.Horn)
        {
            int grain=s==Skin.Beam?y:x;
            int along=s==Skin.Beam?x:y;
            value*=(grain%6) switch {0=>.64f,1=>1.19f,3 when (along/4+grain)%5<2=>.78f,_=>1};
        }
        if(s==Skin.Skull && p.y<1.235f && p.z>.18f && Abs(p.x)<.122f)
            value*=x%2==0?.62f:1;
        if(s==Skin.Steel)
        {
            float ridge=Abs(p.x)-Abs(p.y-1.039f)*.6f;
            value*=ridge>0?.85f:1.14f;
        }
        if(s==Skin.Iron && id==2 && Abs(c.normal.y)<.3f && (Abs(p.y-.416f)<.017f || Abs(p.y-.593f)<.017f)
            && Abs(Vector3.Dot(p-c.origin,c.u)-c.span.x*.5f)<.018f)tone=0xc28957;
        if(s==Skin.Rope)value*=(x+y)%3==0?.62f:1.04f;
        if(s==Skin.Rivet && Abs(c.normal.y)<.5f)
        {
            float local=Vector3.Dot(p-c.origin,c.v);
            float d=Abs(local-c.span.y*.5f);
            if(x%8<2 && d<.023f){tone=d>.014f?0x493535:0xffcb82;}
        }
        if(s==Skin.Violet)value*=y%4==0?.78f:1;
        if(s==Skin.Blade && Abs(p.x)<.012f)tone=0x7e1c2b;
        if(dist<.011f && s is not (Skin.Black or Skin.RuneBed or Skin.Skull or Skin.Wine))
            value*=s is Skin.Iron or Skin.Brass or Skin.Rivet?1.33f:1.12f;
        return Pigment(tone)*value;
    }
}
