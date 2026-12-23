using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    // A single static canvas mesh behind the draft. All positions use the 1440x810 design grid.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LevelAscensionArt : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Color32 night=new(8,17,35,250),ice=new(95,240,235,255),gold=new(255,207,108,255);
            Color32 horizon=new(25,57,87,255),dim=new(45,108,137,255);
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d,Color32 start,Color32 end)
            {
                int k=mesh.currentVertCount;
                mesh.AddVert(new Vector3(a.x,-a.y),start,Vector2.zero);
                mesh.AddVert(new Vector3(b.x,-b.y),start,Vector2.zero);
                mesh.AddVert(new Vector3(c.x,-c.y),end,Vector2.zero);
                mesh.AddVert(new Vector3(d.x,-d.y),end,Vector2.zero);
                mesh.AddTriangle(k,k+1,k+2);mesh.AddTriangle(k,k+2,k+3);
            }
            void Star(float x,float y,float r,Color32 color)
            {
                Quad(new(x-r,y),new(x,y-r*2),new(x+r,y),new(x,y+r*2),color,color);
                Quad(new(x-2*r,y),new(x,y-r*.5f),new(x+2*r,y),new(x,y+r*.5f),color,color);
            }
            Quad(new(22,21),new(1418,21),new(1418,789),new(22,789),night,night);
            Quad(new(22,21),new(1418,21),new(1418,179),new(22,179),horizon,night);
            Quad(new(1048,192),new(1389,192),new(1389,704),new(1048,704),new Color32(23,48,69,255),new Color32(12,25,44,255));
            Quad(new(1048,192),new(1389,192),new(1389,195),new(1048,195),ice,dim);
            for(int side=-1;side<=1;side+=2)
            {
                float X(float x)=>720+side*x;
                Quad(new(X(12),177),new(X(12),179),new(X(680),179),new(X(680),177),ice,dim);
            }
            Star(720,178,5,gold);
            for(int j=0;j<3;j++)
            {
                int x=1069+j*9;
                Quad(new(x,234),new(x+6,234),new(x+6,222-j*7),new(x,222-j*7),dim,ice);
            }
        }
    }
}
