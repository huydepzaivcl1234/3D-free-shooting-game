using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

// Construction coordinates are metres, Y up, front +Z. No scripts on the finished props.
public static partial class MegabonkShrineMeshGenerator
{
    enum Skin { Slate, Rock, Moss, Oak, Beam, Bone, Horn, Iron, Brass, Rivet, Linen, Fold,
        Red, Black, Gem, Glow, Violet, Steel, Edge, Rope, Trim, Skull, RuneBed, Blade, Wine, Crack }

    sealed class Carving
    {
        readonly List<Vector3> points = new();
        readonly List<int> indices = new();
        readonly List<Vector2> tags = new();
        public Mesh Build(int id, Mesh source)
        {
            switch(id)
            {
                case 0: Obelisk(); break;
                case 1: Totem(); break;
                case 2: Altar(); break;
                case 3: Priest(); break;
                case 4: Crown(source); break;
            }
            var m = new Mesh();
            m.SetVertices(points);
            m.SetTriangles(indices,0);
            m.SetUVs(0,tags);
            m.RecalculateNormals();
            return m;
        }

        void Face(Skin s, params Vector3[] ring)
        {
            int start=points.Count;
            foreach(var p in ring) { points.Add(p); tags.Add(new Vector2((int)s,0)); }
            for(int i=2;i<ring.Length;i++)
            {
                indices.Add(start); indices.Add(start+i-1); indices.Add(start+i);
            }
        }

        // Chamfered square cross section, in positive winding when seen from above.
        static Vector3[] Rim(float y,float x,float z,float cut=.36f)
        {
            float a=x*(1-cut), b=z*(1-cut);
            return new Vector3[]{ new(-a,y,z),new(a,y,z),new(x,y,b),new(x,y,-b),
                new(a,y,-z),new(-a,y,-z),new(-x,y,-b),new(-x,y,b) };
        }

        static Vector3[] Round(Vector3 center,float x,float z,int n,float phase=0)
        {
            var row=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                float a=phase+2*PI*i/n;
                row[i]=center+new Vector3(Sin(a)*x,0,Cos(a)*z);
            }
            return row;
        }

        void Join(Vector3[] a,Vector3[] b,Skin s)
        {
            for(int i=0;i<a.Length;i++)
            {
                int next=(i+1)%a.Length;
                Face(s,a[i],a[next],b[next],b[i]);
            }
        }

        void Stack(Vector3[] first,params (Skin skin,Vector3[] rim)[] rows)
        {
            foreach(var row in rows) { Join(first,row.rim,row.skin); first=row.rim; }
            Face(rows[^1].skin,first);
        }

        void Band(float y,float height,float x,float z,Skin skin,float cut=.36f)
            => Stack(Rim(y,x,z,cut),(skin,Rim(y+height,x,z,cut)));

        void Bar(Vector3 a,Vector3 b,float w,float depth,Skin skin,int n=4,bool caps=true)
        {
            var rot=Quaternion.FromToRotation(up,b-a);
            var offsets=Round(zero,w,depth,n,PI/n).Select(o=>rot*o).ToArray();
            var low=offsets.Select(o=>a+o).ToArray();
            var high=offsets.Select(o=>b+o).ToArray();
            Join(low,high,skin);
            if(caps){Face(skin,high);Face(skin,low.Reverse().ToArray());}
        }

        void Plinth(float r,float d)
        {
            Stack(Rim(0,r*.95f,d*.95f),
                (Skin.Iron,Rim(.034f,r,d)),(Skin.Rock,Rim(.144f,r,d)),
                (Skin.Moss,Rim(.18f,r*.93f,d*.93f)));
            Stack(Rim(.175f,r*.816f,d*.816f),
                (Skin.Slate,Rim(.205f,r*.87f,d*.87f)),(Skin.Rock,Rim(.274f,r*.87f,d*.87f)),
                (Skin.Moss,Rim(.304f,r*.81f,d*.81f)));
        }

        // Each glyph sits below the lip of a dark, sloped channel on the four main faces.
        void Rune(float y,int side,int glyph)
        {
            var q=Quaternion.Euler(0,90*side,0);
            Vector3 P(Vector2 uv,float height)
            {
                float h=y+uv.y;
                return q*new Vector3(uv.x,h,.304f-(h-.30f)*.062f+height);
            }
            void Stroke(float x,float v,float u,float b)
            {
                var a=new Vector2(x,v);var c=new Vector2(u,b);
                var h=Vector2.Perpendicular(c-a).normalized;
                var inner=h*.012f;var outer=h*.026f;
                Face(Skin.Glow,P(a-inner,.004f),P(c-inner,.004f),P(c+inner,.004f),P(a+inner,.004f));
                Face(Skin.RuneBed,P(a-outer,.011f),P(c-outer,.011f),P(c-inner,.004f),P(a-inner,.004f));
                Face(Skin.RuneBed,P(c+outer,.011f),P(a+outer,.011f),P(a+inner,.004f),P(c+inner,.004f));
            }
            if(glyph==0)
            {
                Stroke(-.062f,-.082f,-.062f,.085f); Stroke(.062f,-.082f,.062f,.085f);
                Stroke(-.062f,.084f,.062f,-.048f); Stroke(-.062f,-.048f,.062f,.084f);
            }
            if(glyph==1)
            {
                Stroke(-.05f,-.08f,-.05f,.08f);Stroke(-.05f,-.01f,.064f,.077f);
                Stroke(-.05f,-.073f,.064f,.014f);
            }
            if(glyph==2)
            {
                Stroke(-.064f,-.065f,-.064f,.075f);Stroke(-.064f,.075f,.058f,.015f);
                Stroke(.058f,.015f,.058f,-.071f);
            }
        }

        void Obelisk()
        {
            Plinth(.49f,.49f);
            Vector3[] Step(float y)
            {
                float a=.304f-(y-.30f)*.062f;
                return Rim(y,a,a,.28f);
            }
            Stack(Step(.296f),(Skin.Slate,Step(.734f)),(Skin.Slate,Step(1.55f)));
            foreach(float y in new[]{.70f,1.49f})
            {
                float a=.34f-(y-.30f)*.062f;
                Band(y-.019f,.096f,a,a,Skin.Iron,.29f);
                Band(y,.059f,a+.008f,a+.008f,Skin.Rivet,.29f);
            }
            var crown=Rim(1.664f,.212f,.208f);
            for(int i=0;i<8;i++)crown[i].y+=new[]{.03f,.0f,-.057f,.038f,.07f,.02f,-.01f,.04f}[i];
            Stack(Step(1.55f),(Skin.Slate,crown),(Skin.Rock,Rim(1.825f,.097f,.085f).Select(p=>p+new Vector3(.02f,p.x*.38f,-.02f)).ToArray()),
                (Skin.Rock,Rim(1.913f,.026f,.021f).Select(p=>p+new Vector3(.055f,0,-.04f)).ToArray()));
            for(int i=0;i<4;i++){Rune(.514f,i,0); Rune(.916f,i,1); Rune(1.14f,i,2); Rune(1.365f,i,1);}
        }

        void Horn(int sign,bool ram)
        {
            Vector4[] path=ram ? new Vector4[]{
                new(.122f,1.452f,.16f,.092f),new(.226f,1.566f,.156f,.092f),new(.34f,1.61f,.155f,.08f),
                new(.459f,1.565f,.18f,.064f),new(.537f,1.464f,.212f,.046f),new(.511f,1.335f,.265f,.006f)}
                :new Vector4[]{new(.185f,1.515f,.105f,.094f),new(.29f,1.59f,.113f,.088f),
                new(.378f,1.701f,.12f,.064f),new(.403f,1.817f,.135f,.042f),new(.366f,1.97f,.16f,.003f)};
            Vector3[] last=null;
            for(int i=0;i<path.Length;i++)
            {
                var p=path[i];
                var tangent=path[Min(i+1,path.Length-1)]-path[Max(i-1,0)];
                var rotation=Quaternion.FromToRotation(up,new Vector3(sign*tangent.x,tangent.y,0));
                var row=Round(zero,p.w,p.w,6).Select(v=>rotation*v+new Vector3(sign*p.x,p.y,p.z)).ToArray();
                if(last!=null)Join(last,row,ram?Skin.Horn:i==2?Skin.Brass:Skin.Oak);
                last=row;
            }
        }

        void Totem()
        {
            Stack(Rim(0,.51f,.41f),(Skin.Rock,Rim(.111f,.50f,.403f)),(Skin.Moss,Rim(.157f,.46f,.36f)));
            for(int i=0;i<8;i++)
            {
                var c=new Vector3(.288f*Sin(i*PI/4),.13f,.218f*Cos(i*PI/4));
                float h=.13f+.035f*(i%3);
                Stack(Round(c,.152f,.139f,5,i),(Skin.Slate,Round(c+up*h*.73f,.142f,.13f,5,i)),
                    (Skin.Rock,Round(c+up*h+right*.026f,.091f,.09f,5,i)));
            }
            for(int i=0;i<3;i++)
                Bar(up*(.704f+i*.037f),up*(.735f+i*.037f),.134f,.131f,Skin.Rope,6,false);
            Bar(up*.146f,up*1.825f,.133f,.114f,Skin.Oak);
            Bar(new(-.58f,1.119f,.055f),new(.58f,1.16f,.055f),.121f,.116f,Skin.Beam);
            foreach(float y in new[]{.55f,1.708f})Bar(up*y,up*(y+.073f),.147f,.133f,Skin.Iron);
            Vector3[] Head(float y,float z,float w,float d)=>Round(new(0,y,z),w,d,8,PI/8);
            Stack(Head(.946f,.30f,.035f,.069f),(Skin.Bone,Head(1.205f,.278f,.095f,.113f)),
                (Skin.Bone,Head(1.305f,.22f,.204f,.174f)),(Skin.Bone,Head(1.45f,.18f,.213f,.16f)),
                (Skin.Bone,Head(1.57f,.142f,.114f,.096f)));
            Face(Skin.Black,new(-.027f,1.112f,.391f),new(0,.96f,.376f),new(.027f,1.112f,.391f),new(0,1.158f,.398f));
            foreach(int k in new[]{-1,1})
            {
                Horn(k,true);
                Socket(k);
                for(int i=0;i<3;i++)
                {
                    float a=k*(.33f+i*.038f);
                    Bar(new(a,1.14f+k*.012f,.055f),new(a+.032f,1.14f+k*.012f,.055f),.149f,.145f,Skin.Rope,5,false);
                }
                var knot=new Vector3(k*.388f,1.139f,.151f);
                var tassel=new Vector3(k*.386f,.826f,.167f);
                Bar(knot,tassel,.012f,.012f,Skin.Rope,3,false);
                Bar(tassel,tassel+down*.145f,.019f,.018f,Skin.Bone,5);
                foreach(float h in new[]{0f,.123f})
                    Bar(tassel+down*h,tassel+down*(h+.026f),.034f,.029f,Skin.Bone,5);
                var bend=new Vector3(k*.246f,.866f,.166f);
                Bar(knot,bend,.018f,.018f,Skin.Rope,3,false);
                Bar(bend,new(0,.774f,.119f),.018f,.018f,Skin.Rope,3,false);
                Bar(bend,bend+down*.065f,.021f,.018f,Skin.Red,4);
            }
        }

        void Socket(int k)
        {
            var pivot=new Vector3(.107f*k,1.343f,.359f);
            var rot=Quaternion.Euler(0,k*24,k*18);
            Vector3[] Eye(float w,float h,float d)=>Round(zero,w,h,6).Select(v=>pivot+rot*new Vector3(v.x,-v.z,d)).ToArray();
            var edge=Eye(.089f,.077f,.047f);
            Join(Eye(.097f,.098f,-.024f),edge,Skin.Bone);
            var well=Eye(.063f,.056f,.019f);
            Join(edge,well,Skin.Black);Face(Skin.Black,well);
            Face(Skin.Glow,Eye(.028f,.025f,.024f));
        }

        void Altar()
        {
            Plinth(.574f,.51f);
            Stack(Rim(.29f,.48f,.424f),(Skin.Slate,Rim(.645f,.47f,.414f)),
                (Skin.Iron,Rim(.67f,.533f,.47f)),(Skin.Rock,Rim(.77f,.533f,.47f)),
                (Skin.Slate,Rim(.798f,.49f,.435f)));
            var rim=Rim(.656f,.484f,.431f);
            for(int i=0;i<8;i++)
            {
                var a=rim[i];var b=rim[(i+1)%8];
                var mid=(a+b)/2;
                var end=mid+down*(i%2==0?.208f:.122f);
                Face(Skin.Violet,a+down*.091f,end,mid,a);
                Face(Skin.Violet,end,b+down*.091f,b,mid);
                var p=mid+down*.078f;
                Bar(p,p+new Vector3(mid.x,0,mid.z).normalized*.023f,.026f,.026f,Skin.Brass,4);
                var v=new Vector3(a.x,0,a.z).normalized;
                var q=a+v*.026f;
                Bar(q+down*.344f,q+up*.135f,.071f,.062f,Skin.Iron);
                Bar(q+up*.137f,q+up*.16f,.073f,.069f,Skin.Rivet);
            }
            Stack(Round(up*.795f,.32f,.236f,8),(Skin.Iron,Round(up*.832f,.268f,.19f,8)),
                (Skin.Crack,Round(up*.835f,.246f,.175f,8)));
            foreach(int k in new[]{-1,1})
            {
                var a=new Vector3(.123f*k,.835f,.061f*k);
                Stack(Round(a,.121f,.098f,6),(Skin.Glow,Round(a+up*.022f,.111f,.084f,6)));
                for(int n=-1;n<=1;n++)
                {
                    var v=Quaternion.Euler(0,n*53,0)*right*k;
                    var b=left*v.z*.016f+forward*v.x*.016f;
                    var center=a+up*.002f;
                    var tail=center+v*.119f+b;
                    Face(Skin.Glow,center-b,center+b,tail+b*.45f,tail-b*.45f);
                }
                Vector3 S(float x,float y)=>a+Quaternion.Euler(0,0,k*31)*new Vector3(x,y,0);
                Bar(S(0,-.065f),S(0,.761f),.092f,.039f,Skin.Steel,4,false);
                foreach(int s in new[]{-1,1})
                    Bar(S(.063f*s,-.055f),S(.063f*s,.742f),.014f,.029f,Skin.Edge,4,false);
                Bar(S(-.166f,.745f),S(.166f,.745f),.049f,.061f,Skin.Brass);
                Bar(S(0,.766f),S(0,.993f),.038f,.038f,Skin.Violet,6);
                Bar(S(0,.976f),S(0,1.03f),.055f,.055f,Skin.Brass,6);
                Bar(S(0,1.03f),S(0,1.062f),.045f,.045f,Skin.Gem,5);
            }
        }

        void Priest()
        {
            Plinth(.514f,.508f);
            Vector3[] Pleats(float y,float r,float d)
            {
                var row=Round(new(0,y,-.074f),r,d,16);
                for(int i=1;i<16;i+=2)row[i]=Lerp(up*y,row[i],.849f);
                return row;
            }
            Stack(Pleats(.3f,.356f,.312f),(Skin.Linen,Pleats(.399f,.324f,.291f)),
                (Skin.Red,Pleats(.425f,.32f,.287f)),(Skin.Fold,Pleats(1.067f,.219f,.214f)),
                (Skin.Linen,Pleats(1.434f,.328f,.266f)));
            foreach(float k in new[]{-1,1})
            {
                Bar(new(.137f*k,.609f,.19f),new(.099f*k,1.409f,.145f),.066f,.022f,Skin.Wine);
                Bar(new(.184f*k,.611f,.195f),new(.146f*k,1.411f,.15f),.009f,.02f,Skin.Brass,4,false);
                var elbow=new Vector3(.27f*k,1.064f,.035f);
                var wrist=new Vector3(.132f*k,1.116f,.289f);
                Bar(elbow,new(.219f*k,1.388f,0),.116f,.125f,Skin.Fold,6);
                Bar(elbow,wrist,.143f,.162f,Skin.Linen,6);
                Bar(Lerp(elbow,wrist,.752f),Lerp(elbow,wrist,.85f),.152f,.171f,Skin.Red,6,false);
                Bar(wrist,new(0,1.121f,.324f),.071f,.059f,Skin.Rock,5);
            }
            Vector3[] Cape(float y,float r)=>Round(new(0,y,-.028f),r,r*.79f,10)
                .Select(p=>p+down*(p.z+.026f)*.309f).ToArray();
            Stack(Cape(1.371f,.393f),(Skin.Trim,Cape(1.401f,.389f)),(Skin.Red,Cape(1.426f,.378f)),
                (Skin.Linen,Cape(1.519f,.248f)));
            Vector3[] Hood(float z,float x,float h)=>Round(zero,x,h,8)
                .Select(p=>new Vector3(p.x*(1+p.z*.95f),1.692f-p.z,z-p.z*.23f)).ToArray();
            Stack(Hood(-.253f,.129f,.149f),(Skin.Fold,Hood(-.052f,.221f,.258f)),
                (Skin.Linen,Hood(.19f,.169f,.184f)),(Skin.Trim,Hood(.207f,.145f,.16f)),
                (Skin.Black,Hood(.034f,.098f,.128f)));
            Face(Skin.Fold,Hood(-.253f,.129f,.149f).Reverse().ToArray());
            Bar(new(0,1.218f,.33f),new(0,1.302f,.33f),.073f,.068f,Skin.Trim);
            Face(Skin.Gem,new(0,1.211f,.381f),new(.041f,1.254f,.381f),new(0,1.296f,.381f),new(-.041f,1.254f,.381f));
            Bar(new(0,.99f,.327f),new(0,1.273f,.327f),.032f,.033f,Skin.Wine);

            Bar(new(-.144f,1.019f,.332f),new(.144f,1.019f,.332f),.034f,.051f,Skin.Red);
            Vector3[] Blade(float y,float w)=>Round(new(0,y,.332f),w,w*.55f,4);
            Stack(Blade(.538f,.002f),(Skin.Blade,Blade(.731f,.063f)),(Skin.Blade,Blade(1.02f,.054f)));
            Face(Skin.Wine,new(-.016f,.93f,.359f),new(0,.57f,.342f),new(.016f,.93f,.359f),new(0,.994f,.366f));
            Vector3[] Bowl(float y,float r)=>Round(new(0,y,.344f),r,r*.863f,8);
            Stack(Bowl(.291f,.087f),(Skin.Rock,Bowl(.353f,.104f)),(Skin.Linen,Bowl(.421f,.188f)),
                (Skin.Red,Bowl(.445f,.195f)),(Skin.Linen,Bowl(.49f,.207f)),(Skin.Trim,Bowl(.49f,.175f)),
                (Skin.Wine,Bowl(.425f,.123f)),(Skin.Glow,Bowl(.423f,.121f)));
        }

        void Crown(Mesh source)
        {
            var t=source.triangles;var uv=source.uv;var v=source.vertices;
            for(int i=0;i<t.Length;i+=3)
            {
                int tile=(int)(8*uv[t[i]].x);
                if(tile<4)continue;
                Vector3 P(int j)=>Vector3.Scale(v[t[i+j]]-new Vector3(0,.995f,.235f),new Vector3(1.16f,1.16f,1.08f))+new Vector3(0,1.035f,.035f);
                Face(tile==6?Skin.Black:Skin.Skull,P(0),P(1),P(2));
            }
            foreach(int k in new[]{-1,1})Horn(k,false);
            Vector3[] Box(float y,float x)=>Rim(y,x,x,.22f);
            Stack(Box(0,.472f),(Skin.Rivet,Box(.104f,.472f)),(Skin.Brass,Box(.142f,.432f)),
                (Skin.Iron,Box(.201f,.424f)),(Skin.Oak,Box(.876f,.319f)),
                (Skin.Rivet,Box(.94f,.344f)),(Skin.Iron,Box(.984f,.396f)),(Skin.Rivet,Box(1.058f,.396f)));
            Stack(Round(up*1.05f,.268f,.261f,8),(Skin.Iron,Round(up*1.14f,.26f,.255f,8)),
                (Skin.Brass,Round(up*1.165f,.245f,.238f,8)));
            for(int i=0;i<4;i++)
            {
                var q=Quaternion.Euler(0,90*i,0);
                Bar(q*new Vector3(.359f,.182f,.359f),q*new Vector3(.269f,.917f,.269f),.055f,.055f,Skin.Iron);
                Vector3[] Gem(float r,float d)=>Round(zero,r,r*1.74f,4)
                    .Select(p=>q*new Vector3(p.x,.551f-p.z,.37f+p.z*.155f+d)).ToArray();
                Join(Gem(.114f,.001f),Gem(.099f,.031f),Skin.Brass);
                Join(Gem(.099f,.031f),Gem(.076f,.01f),Skin.Black);
                Stack(Gem(.076f,.01f),(Skin.Gem,Gem(.023f,.042f)));
            }
            Stack(Round(up*1.58f,.106f,.108f,6),(Skin.Brass,Round(up*1.698f,.074f,.072f,6)),
                (Skin.Oak,Round(up*1.904f,.004f,.004f,6)));
        }
    }
}

