using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal enum Finish { Velvet, Patch, Brass, Instrument, Glass, Timber, Rune, Arcane, Dispatch, Ink }
    internal static partial class StoneSettings
    {
        // Small point-filtered nine-slices. Corners stay crisp as localized content stretches.
        private static readonly Sprite[] trims = new Sprite[10];
        internal static void Trim(Image image, Finish kind)
        {
            if(!image)return;
            int index=(int)kind;
            if(!trims[index])trims[index]=Weave(kind);
            Surface(image,trims[index]);
        }

        private static Sprite Weave(Finish kind)
        {
            var (ground,edge)=kind switch {
                Finish.Velvet=>(0x271d3e,0xba86c5),
                Finish.Patch=>(0x483255,0xe3b577),
                Finish.Brass=>(0x815023,0xffd579),
                Finish.Instrument=>(0x172637,0x598499),
                Finish.Glass=>(0x143d49,0x69dbc7),
                Finish.Timber=>(0x382225,0xeaa14c),
                Finish.Rune=>(0x0d2834,0x5fe5ed),
                Finish.Arcane=>(0x201a38,0xb294fa),
                Finish.Dispatch=>(0x102439,0xfdb858),
                _=>(0x101724,0x446078)
            };
            Color RGB(int v)=>new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,255);
            var baseTone=RGB(ground);var metal=RGB(edge);
            var pixels=new Color32[96*96];
            for(int y=0;y<96;y++)for(int x=0;x<96;x++)
            {
                int u=Mathf.Min(x,95-x),v=Mathf.Min(y,95-y),d=Mathf.Min(u,v);
                int cut=kind switch {Finish.Rune=>17,Finish.Dispatch=>14,Finish.Patch=>4,Finish.Velvet=>6,_=>9};
                int rim=Mathf.Min(d,u+v-cut);
                if(rim<0)continue;
                float value=.83f+.26f*y/95f+.035f*((x*7+y*3+x*y)%4);
                if(kind==Finish.Timber)value+=.085f*((y/3+x/32)%3)-(y%16==0?.24f:0);
                if(kind==Finish.Velvet||kind==Finish.Patch)value+=((u+v)%8==0?.08f:0);
                if(kind==Finish.Instrument || kind==Finish.Dispatch)value-=y%4==0?.08f:0;
                Color c=baseTone*value;
                if(rim<2)c=RGB(0x080e19);
                else if(rim==2)c=metal*(y>48?1f:.65f);
                else if(rim==3)c=baseTone*.52f;
                else if(rim==4)c=Color.Lerp(metal,baseTone,.68f);
                else if(kind==Finish.Patch||kind==Finish.Velvet){
                    if(d==7 && (u+v)%5<3)c=metal*.88f;
                    if(u+v==19)c=metal;
                }
                else if(kind==Finish.Rune||kind==Finish.Arcane){
                    if((u+v==24||u+v==28)&&d<13)c=metal;
                    if(Mathf.Abs(u-14)+Mathf.Abs(v-14)<=3)c=metal;
                }
                else if(kind==Finish.Timber||kind==Finish.Brass){
                    if(d<8||u+v<24)c=metal*(.67f+.26f*(v%3));
                    if((u-10)*(u-10)+(v-10)*(v-10)<7)c=RGB(0x33231e);
                }
                else if(kind==Finish.Dispatch && v<11 && u<32)c=((u+v)/5)%2==0?metal:baseTone;
                else if(kind==Finish.Instrument&&d==6&&u+v<33)c=metal;
                c.a=1; pixels[x+y*96]=c;
            }
            var texture=new Texture2D(96,96,TextureFormat.RGBA32,false){
                name=kind.ToString(),filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            texture.SetPixels32(pixels);texture.Apply(false,true);
            var sprite=Sprite.Create(texture,new Rect(0,0,96,96),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(23,23,23,23));
            sprite.hideFlags=HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
