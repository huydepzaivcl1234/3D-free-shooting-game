using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        internal static System.IDisposable FitRoadsideRoof(Transform phone)
        {
            var canopy=new GameObject("Kite Exchange canopy").transform;
            canopy.SetParent(phone,false);
            canopy.gameObject.layer=phone.gameObject.layer;
            canopy.localRotation=Quaternion.Euler(0,180,0);
            canopy.localScale=new Vector3(.00182f,.0023f,.002f);
            canopy.localPosition=new Vector3(0,1.07f,.6f);
            return new Cabinet(canopy,true);
        }

        // Coordinates use the menu artwork scale, with depth measured away from the viewer.
        private sealed partial class Cabinet : System.IDisposable
        {
            private readonly List<Vector3> points=new();
            private readonly List<Color> colors=new();
            private readonly List<int> triangles=new();
            private readonly Material paint=new(Resources.Load<Shader>("KiteCourier/Enamel"));
            private readonly Transform root;
            private readonly Mesh stand, ribbon;
            private readonly Material enamel=new(Resources.Load<Shader>("KiteCourier/Exchange"));
            private readonly GameObject bow;
            private readonly Transform[] stands=new Transform[6];
            private readonly GameObject rails;

            private static Color Tint(int hex) => ((Color)new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255)).linear;

            private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color bottom,Color top)
            {
                int n=points.Count;
                points.Add(a);points.Add(b);points.Add(c);points.Add(d);
                colors.Add(bottom);colors.Add(bottom);colors.Add(top);colors.Add(top);
                triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
                triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);
            }

            // Extrude a clipped rectangle with independently lit facets.
            private void Beam(float x,float y,float z,float w,float h,float depth,float bevel,Color paint)
            {
                float l=x-w/2,r=x+w/2,b=y-h/2,t=y+h/2,k=bevel;
                Vector3[] ring={new(l+k,b,z),new(r-k,b,z),new(r,b+k,z),new(r,t-k,z),
                    new(r-k,t,z),new(l+k,t,z),new(l,t-k,z),new(l,b+k,z)};
                var dz=Vector3.forward*depth;
                for(int i=0;i<8;i++)
                {
                    var a=ring[i];var next=ring[(i+1)%8];
                    float light=i switch {0=>.24f,1 or 7=>.42f,2=>.55f,3 or 5=>1.1f,4=>1.5f,_=>.74f};
                    Quad(a,next,next+dz,a+dz,paint*light,paint*(light*.38f));
                }
                Quad(ring[0],ring[1],ring[4],ring[5],paint*.62f,paint);
                Quad(ring[1],ring[2],ring[3],ring[4],paint*.62f,paint);
                Quad(ring[7],ring[0],ring[5],ring[6],paint*.62f,paint);
            }

            private Mesh Bake(string label,out GameObject part)
            {
                var mesh=new Mesh {name=label};
                mesh.SetVertices(points);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);
                mesh.UploadMeshData(true);
                Attach(mesh,label,out part);
                points.Clear();colors.Clear();triangles.Clear();
                return mesh;
            }

            private void Attach(Mesh mesh,string label,out GameObject part,Material material=null)
            {
                part=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
                part.transform.SetParent(root,false);
                part.layer=root.gameObject.layer;
                part.GetComponent<MeshFilter>().sharedMesh=mesh;
                part.GetComponent<MeshRenderer>().sharedMaterial=material ? material : paint;
            }

            // An angled inlay on a front face. Width is perpendicular to the stroke.
            private void Strip(float x,float y,float u,float v,float z,float width,Color tint)
            {
                var p=new Vector3(x,y,z);
                var q=new Vector3(u,v,z);
                var d=new Vector3(y-v,u-x,0).normalized*(width*.5f);
                Quad(p-d,q-d,q+d,p+d,tint*.48f,tint);
            }

            private void Jewel(float x,float y,float z,float w,float h,Color color)
            {
                var l=new Vector3(x-w,y,z); var r=new Vector3(x+w,y,z);
                var t=new Vector3(x,y+h,z); var b=new Vector3(x,y-h,z);
                var m=new Vector3(x-w*.16f,y+h*.18f,z-w*.5f);
                Quad(l,t,m,m,color*1.4f,color*2.3f);
                Quad(t,r,m,m,color*.7f,color);
                Quad(r,b,m,m,color*.25f,color*.8f);
                Quad(b,l,m,m,color*.36f,color*1.3f);
            }

            internal Cabinet(Transform parent,bool canopyOnly=false)
            {
                root=parent;
                Attach(Resources.Load<Mesh>("KiteCourier/ExchangeCanopy"),"Kite • canopy",out _,enamel);
                if(canopyOnly)return;
                Attach(Resources.Load<Mesh>("KiteCourier/ExchangeFrame"),"Kite • exchange",out _,enamel);
                Attach(Resources.Load<Mesh>("KiteCourier/ExchangeRails"),"Display shelves",out rails,enamel);
                var slate=Tint(0x567482);var deep=Tint(0x102738);
                var brass=Tint(0xe9a84c);var gold=Tint(0xffd57a);var teal=Tint(0x168486);
                var light=Tint(0x64ffe5)*2;
                paint.SetTexture("_Masonry",Resources.Load<Sprite>("StoneSettings/DetailWall").texture);
                Beam(0,-17,-91,216,20,177,7,deep);
                Beam(0,-9,-93,202,9,174,4,teal);
                Beam(0,-4,-90,188,8,169,2,slate);
                Beam(0,-11,-94,96,3,3,1,light);
                // A dark inset grounds the object on its turntable.
                Beam(0,-.4f,-42,119,1,85,.4f,deep);
                stand=Bake("Sample plinth",out var first);
                stands[0]=first.transform;
                for(int i=1;i<6;i++) stands[i]=Instantiate(first,root,false).transform;
                Beam(0,56,-58,15,112,116,1,gold);
                Beam(0,56,-8,116,112,16,1,brass);
                Beam(0,104,-58,116,5,116,1,gold);
                ribbon=Bake("Parcel ribbon",out bow);
                bow.SetActive(false);
            }
            internal void Ribbon(Transform sample)
            {
                bow.transform.SetParent(sample,false);
                bow.SetActive(true);
            }
            internal void ClearRibbon(Transform sample)
            {
                if(bow.transform.parent==sample) bow.SetActive(false);
            }
            internal void Hide(int i)=>stands[i].gameObject.SetActive(false);
            internal void Stand(int i,Vector3 at)
            {
                stands[i].gameObject.SetActive(true);
                stands[i].localPosition=at;
            }
            internal void Show(bool visible) => rails.SetActive(visible);
            public void Dispose()
            {
                ReleaseWheel();
                if(ribbon) Destroy(ribbon);
                if(stand) Destroy(stand);
                Destroy(enamel);
                Destroy(paint);
            }
        }
    }
}
