using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        private sealed partial class Cabinet
        {
            private readonly List<Mesh> dialMeshes=new();
            private Transform station, rotor, pawl, flare, crown;
            private Material lacquer;
            private int teeth;

            internal static Color32 Sector(int i) => (i%5) switch
            {
                0=>new Color32(17,143,130,255),
                1=>new Color32(75,91,190,255),
                2=>new Color32(178,63,96,255),
                3=>new Color32(28,119,171,255),
                _=>new Color32(128,65,175,255)
            };

            private static Vector3 Polar(float r,float a,float z)
            {
                float rad=a*Mathf.Deg2Rad;
                return new Vector3(r*Mathf.Sin(rad),r*Mathf.Cos(rad),z);
            }

            // Sweeping a profile around the axle makes both curved faces and cylindrical walls.
            private void Sweep(float r,float z,float outer,float depth,float from,float to,Color inner,Color edge)
            {
                int count=Mathf.CeilToInt((to-from)/4);
                for(int i=0;i<count;i++)
                {
                    float a=Mathf.Lerp(from,to,(float)i/count);
                    float b=Mathf.Lerp(from,to,(float)(i+1)/count);
                    Quad(Polar(r,a,z),Polar(r,b,z),Polar(outer,b,depth),Polar(outer,a,depth),inner,edge);
                }
            }

            private Transform Part(string name,Transform parent)
            {
                dialMeshes.Add(Bake(name,out var go));
                go.transform.SetParent(parent,false);
                return go.transform;
            }

            internal void BuildWheel(int count)
            {
                if(station || count==0)return;
                var bronze=Tint(0x9e5327);
                var brass=Tint(0xe5a84c);
                var ivory=Tint(0xffe29a);
                var steel=Tint(0x304457);
                var shadow=Tint(0x0d1726);
                var opal=Tint(0x6bffdf)*1.65f;
                float step=360f/count;
                teeth=count*4;

                // Rear casting, saddle feet and copper supports.
                Beam(0,-252,20,396,34,96,12,steel);
                Beam(0,-246,14,380,8,12,3,brass);
                foreach(int side in new[]{-1,1})
                {
                    Strip(side*166,-236,side*225,-79,33,46,bronze);
                    Strip(side*166,-236,side*225,-79,30,17,brass);
                    Beam(side*169,-236,6,68,34,64,8,steel);
                    Jewel(side*169,-236,2,12,12,opal);
                }
                Sweep(0,51,265,51,0,360,steel,shadow);
                Sweep(265,51,265,-2,0,360,shadow,bronze);
                Sweep(257,-10,265,-2,0,360,ivory,bronze);
                Sweep(226,-10,257,-10,0,360,shadow,steel);
                for(int i=0;i<40;i++)
                {
                    float a=i*9;
                    Sweep(246,-13,254,-13,a+1,a+8,brass,bronze);
                    Sweep(238,-13,242,-13,a+.4f,a+8.6f,opal*.45f,opal);
                }
                station=Part("Meridian • wheel cradle",root);
                station.localPosition=new Vector3(-201,414,0);

                Sweep(0,-19,235,-19,0,360,shadow,bronze);
                Sweep(232,-28,235,-19,0,360,brass,bronze);
                Sweep(222,-28,232,-28,0,360,bronze,ivory);
                for(int i=0;i<count;i++)
                {
                    float a=(i-.5f)*step,b=a+step;
                    Color enamel=((Color)Sector(i)).linear;
                    Sweep(43,-23,222,-23,a,b,bronze,brass);
                    Sweep(51,-25,217,-25,a+1,b-1,enamel*.32f,enamel);
                    Sweep(203,-27,206,-27,a+3,b-3,brass,ivory);
                    Sweep(210,-27,217,-27,a+2,b-2,enamel*.75f,enamel*.3f);
                    Sweep(52,-30,221,-30,a-.65f,a+.65f,brass,ivory);
                    var stud=Polar(195,a,-35);
                    Beam(stud.x,stud.y,stud.z,14,14,8,5,bronze);
                    Beam(stud.x,stud.y,stud.z-2,8,8,4,3,ivory);
                }
                for(int i=0;i<teeth;i++)
                {
                    float a=(i+.5f)*360/teeth;
                    Sweep(217,-39,231,-39,a-1.6f,a+1.6f,bronze,ivory);
                    Sweep(231,-39,231,-25,a-1.6f,a+1.6f,brass,bronze);
                }
                rotor=Part("Kite • enamel rotor",station);
                lacquer=new Material(paint);
                lacquer.SetFloat("_Wheel",1);
                rotor.GetComponent<MeshRenderer>().sharedMaterial=lacquer;

                // The fixed bearing carries a faceted crystal and a hinged top pointer.
                Sweep(0,-45,55,-45,0,360,steel,shadow);
                Sweep(48,-53,57,-38,0,360,ivory,bronze);
                Sweep(39,-51,45,-51,0,360,brass,bronze);
                Jewel(0,0,-56,27,36,opal);
                crown=Part("Aether bearing",station);
                var tip=new Vector3(0,-63,-53);
                Quad(new(-25,0,-53),new(25,0,-53),tip,tip,ivory,bronze);
                Beam(0,3,-55,55,38,32,12,brass);
                Beam(0,3,-60,44,31,10,10,shadow);
                Jewel(0,2,-63,12,14,opal);
                pawl=Part("Brass clicker",station);
                pawl.localPosition=new Vector3(-3,257,0);

                Sweep(206,-34,215,-34,-step*.5f+3,step*.5f-3,ivory,opal);
                foreach(int side in new[]{-1,1})
                {
                    float a=side*(step*.5f-1.7f);
                    Sweep(56,-34,208,-34,a-.8f,a+.8f,ivory,opal);
                    for(int i=0;i<4;i++)
                    {
                        var p=Polar(266+i%2*12,side*(8+i*8),-40);
                        Jewel(p.x,p.y,p.z,5,10,ivory*2);
                    }
                }
                flare=Part("Prize lights",station);
                flare.gameObject.SetActive(false);
                station.gameObject.SetActive(false);
            }

            internal void Turn(float angle,bool spinning,float elapsed)
            {
                if(!station)return;
                station.gameObject.SetActive(true);
                rotor.localRotation=Quaternion.Euler(0,0,angle);
                float pulse=spinning?Mathf.Repeat(angle*teeth/360+.5f,1):0;
                pawl.localRotation=Quaternion.Euler(0,0,-22*Mathf.Pow(1-pulse,3)*(spinning?1:0));
                bool won=elapsed>=0;
                float kick=won?Mathf.Exp(-elapsed*3)*Mathf.Sin(elapsed*15):0;
                crown.localScale=Vector3.one*(1+.26f*kick);
                flare.gameObject.SetActive(won);
                flare.localScale=Vector3.one*(1+.04f*kick);
                lacquer.SetFloat("_Shine",spinning?.75f:won?Mathf.Exp(-elapsed*2):0);
            }

            internal void HideWheel()
            {
                if(station)station.gameObject.SetActive(false);
            }

            private void ReleaseWheel()
            {
                foreach(var mesh in dialMeshes) Destroy(mesh);
                if(lacquer)Destroy(lacquer);
            }
        }
    }
}
