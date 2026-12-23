using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        private sealed partial class SupplyBay
        {
            private readonly Dictionary<string,Sprite> finishes = new();
            private readonly List<Sprite> cuts = new();
            private readonly Dictionary<string,Sprite> glyphs = new();
            private Texture2D keys;

            private Sprite Surface(string id)
            {
                if(finishes.TryGetValue(id,out var s)) return s;
                var source=Resources.Load<Sprite>("StoneSettings/"+id);
                int edge=id switch { "MenuStart"=>22, "Stone"=>9, "MenuWallet"=>5, _=>0 };
                s=source;
                if(edge>0)
                {
                    s=Sprite.Create(source.texture,source.rect,Vector2.one*.5f,50,0,SpriteMeshType.FullRect,Vector4.one*edge);
                    cuts.Add(s);
                }
                return finishes[id]=s;
            }

            private void Finish(Image image,string id)
            {
                image.sprite=Surface(id);
                image.type=image.sprite.border==Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
                image.color=Color.white;
            }

            private void EngraveKeys()
            {
                // Pixel silhouettes use the same palette as the portal lens and brass inlay.
                const int cell=20;
                keys=new Texture2D(cell*6,cell,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
                var pixels=new Color32[keys.width*cell];
                void Draw(string caption,string[] rows)
                {
                    int start=cell*glyphs.Count;
                    for(int pass=0;pass<2;pass++)
                    for(int y=0;y<rows.Length;y++)
                    for(int x=0;x<rows[y].Length;x++)
                    {
                        char mark=rows[y][x];
                        if(mark=='.')continue;
                        int n=start+(cell-rows[y].Length)/2+x+((cell+rows.Length)/2-1-y)*keys.width;
                        if(pass==0)
                        {
                            for(int dy=-2;dy<=1;dy++)
                            for(int dx=-1;dx<=1;dx++)
                                pixels[n+dy*keys.width+dx]=new Color32(10,25,33,255);
                        }
                        else pixels[n]=mark switch
                        {
                            'o'=>new Color32(255,191,81,255),
                            's'=>new Color32(183,100,43,255),
                            'a'=>new Color32(74,235,211,255),
                            't'=>new Color32(26,133,134,255),
                            _=>new Color32(255,244,192,255)
                        };
                    }
                    var icon=Sprite.Create(keys,new Rect(start,0,cell,cell),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
                    cuts.Add(icon);
                    glyphs[caption]=icon;
                }
                Draw("Department 0",new[]{
                    "...##.....##...","..#oo#...#oo#..",".#oooo###oooo#.","#ooooooaoooooo#",
                    "oooooooaooooooo","soo.ooaaaoo.oos",".s..ooooooo..s.","....ooooooo....",
                    "....ooooooo....","....ooooooo....","....#######....","....sssssss...."});
                Draw("Forward",new[]{
                    "........o.....","........oo....","........ooo...","oooooooooooo..",
                    "ooooooooooooo.","oooooooooooooo","sssssssssoooo.","........oooo..",
                    "........ooo...","........oo....","........o....."});
                Draw("Department 2",new[]{
                    "....#####....","..##oo#oo##..",".#aaao#oooo#.",".oaaaosoooos.",
                    "#oaaaosooooss","#ooos###sssos","####o#a#o####","oooss###soooo",
                    "sooooosoaaaas",".soooosoaaas.",".soooo#oaaas.","..ssoo#ooss..","....sssss...."});
                Draw("Back",new[]{
                    ".....#.........","....##.........","...###.........","..####.........",
                    ".############..","##############.","soooooooooooooo",".soooo......ooo",
                    "..sooo......ooo","...soo......ooo","....so......ooo",".....s.......ss"});
                Draw("Trade",new[]{
                    "..........##...",".........#aa#..","........#aaa#..",".......#aaa#...",
                    "..##..#aaa#....",".#aa##aaa#.....","..#aaaaa#......","...#aaa#.......","....#a#........"});
                Draw("Cancel",new[]{
                    "##.......##","###.....###",".ooo...ooo.","..ooo.ooo..","...ooooo...","....ooo....",
                    "...ooooo...","..ooo.ooo..",".ooo...ooo.","ooo.....ooo","ss.......ss"});
                glyphs["Trial spin"]=glyphs["Department 2"];
                keys.SetPixels32(pixels);
                keys.Apply(false,true);
            }

            private void ReleaseKeys()
            {
                foreach(var s in cuts) Destroy(s);
                Destroy(keys);
            }
        }
    }
}
