using System.Collections.Generic;
using UnityEngine;


namespace MiningSimulator.Ores
{
    // Original 16 px glyphs. Palette slots a/b/c are the dyed parts of a skin.
    internal static class OutpostGlyphs
    {
        internal enum Mark { Master, Music, Impact, Mouse, Tome, Freight, Reroll, Capsule, Purse, Heart, Blade, Shield, Volley, Wing }
        private static readonly Dictionary<(Mark,Color32),Sprite> cache=new();
        internal static Sprite Get(Mark mark)=>Get(mark,Color.white);
        internal static Sprite Get(Mark mark,Color32 tint)
        {
            if(cache.TryGetValue((mark,tint),out var old)&&old)return old;
            string[] rows=mark switch
            {
                Mark.Volley=>new[]{
                    "..........####..",".........#QQQQ#.","........#QWWWQT#","....###.#QWWWQT#",
                    "...#WWQ#TQWWQQT#","...#WQT#TTQQTT#.","..#TQT#.TTTT##..",".#TT#..TTTT#....",
                    ".T#...TTTT#.###.",".....TTT#..#WWQ#","....TTT#...#WQT#","...TT#....TQQT#.",
                    "..T#.....TTT##..",".T......TT#.....",".......T........"},
                Mark.Wing=>new[]{
                    ".............###","..........###WW#",".......###WWWWQ#",".....##WWWWQQT#.",
                    "....#WWWQQTT##..","...#WWQQTWWWW#..","..#WWQTWWWQQ#...",".#WWWTTQQTT#....",
                    ".#WWQTWWWW#.....","#YWQTWWQQ#......","#GYQTQQT#.......",".#GYTTT#........",
                    "..#GYY#.........","...#G#..........","....#..........."},
                Mark.Heart=>new[]{
                    "................","...###....###...","..#QQQ#..#QQQ#..",".#QWWWQ##QQTTT#.",
                    "#QWWQQQQQQTTTTV#","#QWQQQQQQTTTTTV#","#QQQWWQQTTTTTVV#","#TWWWYWWWWWWTVV#",
                    ".#TTWYWTTTTTVV#.","..#TTWTTTTTVV#..","...#TTTTTTVV#...","....#TVVVVV#....",
                    ".....#VVVV#.....","......#PP#......",".......##......."},
                Mark.Blade=>new[]{
                    "............####","...........#WWQ#","..........#WWQT#","..Y......#WWQT#.",
                    ".YWY....#WWQT#..","..Y....#WWQT#...","......#WWQT#..Y.","..##.#WWQT#..YWY",
                    "..#Y#WWQT#....Y.","...#YQQT#.......","....#YQ#........","...#G#YY#.......",
                    "..#G#.#Y#.......",".#G#...#........","#YY#............","###............."},
                Mark.Shield=>new[]{
                    ".......YY.......",".....YYWWYY.....","..YYYWWQQWWYYY..",".#YWWQQTTQQWWY#.",
                    ".#YQQTTYYTTQQY#.",".#YQTTTYYTTTQY#.",".#GQTYYYYYYTQG#.",".#GQTTTYYTTTQG#.",
                    ".#GQTTTYYTTTQG#.","..#GQTTTTTTQG#..","..#GGQTTTTQGG#..","...#GGQTTQGG#...",
                    "....#GGQQGG#....",".....#GGGG#.....","......#GG#......",".......##......."},
                Mark.Master=>new[]{
                    ".......##.......","......#W#...Q...",".....#WY#....Q..","....#WYY#.Q...T.",
                    ".###WYYY#..Q..T.","#WW#YYYG#...T..T","#YY#YYYG#...T..T","#YG#YGGG#...T..T",
                    "#YG#YGGG#...T..T","#GG#YGGG#..Q...T",".###GGGG#.Q...T.","....#GGG#.....T.",
                    ".....#GG#....T..","......#G#...T...",".......##......."},
                Mark.Music=>new[]{
                    "..........#####.","......####WQQQ#.","...###WQQQQTTT#.","...#QQQTTT####..",
                    "...#TT####..#T#.","...#Q#......#T#.","...#Q#......#T#.","...#Q#......#T#.",
                    "...#Q#....###T#.","...#Q#...#WQQT#.",".###Q#...#QTTT#.","#WQQQ#...#TTT#..",
                    "#QQTT#....###...","#TTT#...........",".###............"},
                Mark.Impact=>new[]{
                    "......##........","......#W#...##..","..##..#WY#.#G#..","..#R##WYY##YG#..",
                    "...#RYYYYYYG#...","..##YYWWYYYG###.","##RYYWWWWWYYYG#.",".#GYYWWWWYYGG#..",
                    "..#RYYWWYYG##...","...#GYYYYYRG#...",".##GYGR#RYGR#...","..###R#.#RG#....",
                    "....#R#..#R#....","....##....##...."},
                Mark.Mouse=>new[]{
                    "......####......",".....#QQ#T#.....","....#Q##..#.....","....#T#.........",
                    "...#########....","..#WQQ#W#VVV#...",".#WQQQ#Y#VVVP#..",".#QQQT#G#VVPP#..",
                    ".#TTTT###VPPP#..",".#############..",".#VVVVVVVVVPP#..",".#VVVWWVVVPPP#..",
                    "..#VVVVVPPPP#...","..#PPPPPPPPP#...","...#########...."},
                Mark.Tome=>new[]{
                    "....##########..","...#WWWWWWWWYG#.","..#GGGGGGGGGGG#.",".#YVVVVVVVVVVY#.",
                    ".#GVPVVQVVVPVG#.",".#YVVVQWQVVVVY#.",".#YVVQWWWQVVVY#.",".#YVVVQWQVVVVY#.",
                    ".#GVPVVQVVVPVG#.",".#YVVVVVVVVVVY#.",".#GGGGGGGGGGGG#.",".#WWWWWWWWWWYG#.",
                    ".#YWWWRRWWWWYG#.",".#####RR#######.","......R........."},
                Mark.Freight=>new[]{
                    "......YYYY......","....YYWWGGYY....","..YYWWGGWWGGYY..",".#YYGGWWGGWWGG#.",
                    ".#GGWWGGWWGGYY#.","Q#RGGGWWGGYYYG#.","TQ#RRGGGYYYGGTQ.",".T#RRRG#YYGG#QT.",
                    "..#RRRG#YGGG#T..","..#RRGQWQGGG#...","..#GRRG#YGGG#...","...#GRG#YGG#....",
                    "....##G#GG#.....","......###......."},
                Mark.Reroll=>new[]{
                    ".....QQQQQ......","...QQQTTTQQQ.Q..","..QQT......QQQ..",".QQT......QQQQ..",
                    ".QT......QQQQQ..","QT..............","QT...........YT.",".T...........YG.",
                    ".............YG.",".YYYYY......YY..",".YYYY......YYG..",".YYY......YYG...",
                    ".Y.YYYGGYYYG....",".....YYYY......."},
                Mark.Purse=>new[]{
                    "....YY..YY......","...#YWYYWY#.....","....#YGGY#......","....#TTTT#......",
                    "...#GGYYGG#.....","..#YWWYYYYG#....",".#YWYYYYYYGG#...",".#YYYGWWGGGG#...",
                    "#YYYGWYYWGGGG#..","#YYYGWYYWGGGG#..","#YYYGGWWGGGGG#..","#GYYGGGGGGGGG#..",
                    ".#GGGGGGGGGG#...","..##########...."},
                _=>new[]{
                    ".....######.....","....#WWaaab#....","...#WWaaaaab#...","...#Waaaaaab#...",
                    "...#aa#aa#ab#...","...#aa#aa#ab#...","...#aaaaaaab#...","...#a#aaaa#b#...",
                    "..Y#ab####bb#Y..",".YW#bbbbbbbc#WY.","#WW#bbbbbbbc#WW#",".##.#cccccc#.##.",
                    ".....#W##W#.....","....#YY##YY#....","...#RRR##RRR#...","...####..####..."}
            };
            Color dye=tint;
            var pixels=new Color32[256];
            for(int y=0;y<rows.Length;y++)for(int x=0;x<rows[y].Length;x++)
            {
                Color color=rows[y][x] switch {
                    '#'=>new Color32(13,15,32,255),'W'=>new Color32(255,246,213,255),
                    'Y'=>new Color32(255,200,70,255),'G'=>new Color32(182,93,28,255),
                    'R'=>new Color32(244,68,63,255),'V'=>new Color32(174,124,245,255),
                    'P'=>new Color32(99,51,161,255),'Q'=>new Color32(102,255,232,255),
                    'T'=>new Color32(33,162,191,255),'a'=>dye,
                    'b'=>Color.Lerp(dye,new Color(.16f,.11f,.28f),.27f),
                    'c'=>Color.Lerp(dye,new Color(.09f,.05f,.21f),.54f),_=>Color.clear};
                pixels[(15-y)*16+x]=color;
            }
            var tex=new Texture2D(16,16,TextureFormat.RGBA32,false){name=mark.ToString(),filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels32(pixels);tex.Apply(false,true);
            var icon=Sprite.Create(tex,new Rect(0,0,16,16),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            icon.name=mark.ToString();
            return cache[(mark,tint)]=icon;
        }
    }
}
