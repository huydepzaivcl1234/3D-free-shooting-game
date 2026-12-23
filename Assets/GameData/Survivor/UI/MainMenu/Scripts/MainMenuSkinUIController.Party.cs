using TMPro;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MainMenuSkinUIController
    {
        // The two capsule portraits share one pixel grid with the brass relay on the right.
        private void StylePartyButton()
        {
            var hit = (UnityEngine.UI.Image)multiplayer.targetGraphic;
            hit.sprite = null;
            hit.color = Color.clear;
            hit.rectTransform.sizeDelta = new Vector2(624,96);
            var face = Flat(hit.transform, "Link terminal", 0,0,624,96,Color.white);
            face.sprite = MakeSprite("Link terminal",156,24,(x,y) =>
            {
                int u = Mathf.Min(x,155-x), v = Mathf.Min(y,23-y);
                int edge = Mathf.Min(Mathf.Min(u,v),u+v-4);
                if (edge < 0) return Color.clear;
                if (edge == 0 || y == 1) return new Color32(8,18,25,255);
                if (edge == 1) return new Color32(132,154,148,255);
                if (edge == 2) return new Color32(33,52,61,255);
                if (edge == 3) return y > 12 ? new Color32(76,169,167,255) : new Color32(21,83,94,255);
                if (u < 10 && v > 6 && (u+y)%4 < 2) return new Color32(180,123,55,255);
                if (u < 36 && v == 5) return new Color32(46,102,110,255);
                return y > 11 ? new Color32(26,65,80,255) : new Color32(19,53,69,255);
            });
            var text = hit.GetComponentInChildren<TMP_Text>(true);
            text.transform.SetParent(face.transform,false);
            text.rectTransform.anchoredPosition = new Vector2(113,-2);
            text.rectTransform.sizeDelta = new Vector2(410,88);
            text.fontSizeMax = text.fontSize = 35;
            text.color = new Color32(229,255,244,255);
            var figures = Flat(face.transform,"Party",59,16,76,60,Color.white);
            string[] pair = {
                "...........####....","....####..#wwaa#...","...#wwgg##waaaat#..",
                "..#wggggg#aaaaat#..","..#gggggg#a#a#at#..","..#g#g#gg#aaaaat#..",
                "..#gggggg#a###at#..","..#g###gg#aaaaat#..",".w#gggggg#aaattt#w.",
                "ww#gggggo#tttttt#ww",".w#gggooo#######.w.","...#oooo#..w..w....",
                "....####...gg.gg...","....w..w...........","...aa.aa..........." };
            figures.sprite = MakeSprite("Capsule duo",19,15,(x,y)=>pair[14-y][x] switch
            {
                '#' => new Color32(7,22,35,255), 'w' => new Color32(254,248,213,255),
                'a' => new Color32(95,246,226,255), 't' => new Color32(27,165,166,255),
                'g' => new Color32(255,203,91,255), 'o' => new Color32(216,111,46,255),
                _ => Color.clear
            });
            for (int i=0;i<3;i++)
                Flat(face.transform,"Signal",532+14*i,48-10*i,9,15+10*i,new Color32(102,241,219,255));
            multiplayer.targetGraphic = face;
            var colors = multiplayer.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1.22f,1.22f,1.22f);
            multiplayer.colors = colors;
            var feedback = hit.gameObject.AddComponent<PixelMenuButtonFeedback>();
            var ring = Outline(face.transform,624,96,StoneSettings.Gold);
            ring.sprite = playButton.targetGraphic.transform.Find("Teal outline").GetComponent<UnityEngine.UI.Image>().sprite;
            feedback.Configure(multiplayer,face.rectTransform,ring);
            feedback.UseMainMenuSounds();
        }

        private void FooterSymbol(UnityEngine.UI.Button button, string[] rows)
        {
            var face = button.targetGraphic.transform;
            if (face.Find("Utility glyph")) return;
            var icon = Flat(face,"Utility glyph",29,16,39,39,StoneSettings.Gold);
            icon.sprite = MakeSprite(button.name+" glyph",13,13,(x,y) => rows[12-y][x]=='#' ? Color.white : Color.clear);
            var label = face.GetComponentInChildren<TMP_Text>(true).rectTransform;
            label.anchoredPosition = new Vector2(78,2);
            label.sizeDelta = new Vector2(194,72);
        }
    }
}
