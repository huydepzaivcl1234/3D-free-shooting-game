using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal static partial class StoneSettings
    {
        public static readonly Color32 Gold = new(255, 215, 130, 255);
        public static readonly Color32 Ink = new(255, 243, 216, 255);
        public static readonly Color32 Selected = new(109, 255, 186, 255);
        private static readonly Sprite Wall = Load("Wall");
        private static readonly Sprite Page = Load("Page");
        private static readonly Sprite Stone = Load("Stone");
        private static readonly Sprite Track = Load("Track");
        private static readonly Sprite Jade = Load("Jade");
        private static readonly Sprite Grip = Load("Grip");

        private static Sprite Load(string name) => Resources.Load<Sprite>("StoneSettings/" + name);

        private static void Surface(Image image, Sprite sprite)
        {
            if (!image || !sprite) return;
            image.sprite = sprite;
            image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            image.color = Color.white;
            if (image.TryGetComponent<MiningUiGradient>(out var gradient)) gradient.enabled = false;
        }

        internal static void Apply(GameObject panel)
        {
            var casing = panel.GetComponent<Image>();
            casing.color = Color.clear;
            if (!panel.transform.Find("Mixer backdrop"))
                OutpostArt.Stage(panel.transform, OutpostStage.Mixer, 934, 865, 0, 9);
            if (panel.transform.Find("Design Settings Title") is RectTransform title)
            {
                title.anchoredPosition = new Vector2(36, 277);
                title.sizeDelta = new Vector2(364, 50);
                title.GetComponent<TextMeshProUGUI>().alignment = TextAlignmentOptions.Center;
            }
            foreach (Transform child in panel.transform)
            {
                if (child.name == "Controls Panel" && child is RectTransform controls)
                {
                    controls.sizeDelta = new Vector2(792, 660);
                    LayoutBindings(controls);
                    if (controls.Find("Controls Title") is RectTransform heading)
                    {
                        heading.anchoredPosition = new Vector2(0, 285);
                        heading.GetComponent<TextMeshProUGUI>().alignment = TextAlignmentOptions.Center;
                    }
                    if (controls.Find("Close") is RectTransform close)
                        close.anchoredPosition = new Vector2(347, 285);
                }
                if (child.name == "Graphics Page" || child.name == "Controls Panel")
                    Surface(child.GetComponent<Image>(), Page);
                else if (child.name.StartsWith("Value Badge", System.StringComparison.Ordinal))
                    Surface(child.GetComponent<Image>(), Track);
                else if (child.name == "Design Gear" && child is RectTransform gear)
                {
                    gear.anchoredPosition=new Vector2(-128,275);
                    gear.sizeDelta=new Vector2(94,94);
                    var headphones=gear.GetComponent<Image>();
                    headphones.sprite=OutpostArt.Get(OutpostSceneArt.Sound);
                    headphones.color=Color.white;
                    headphones.preserveAspect=true;
                }
            }
            // Each row reads left to right. Leave the pages under Controls and Graphics alone.
            string[] keys={"Master","Music","SFX","Mouse"};
            for(int i=0;i<keys.Length;i++)
            {
                float y=185-i*65;
                void Fit(string key,float x,float w,float h)
                {
                    if(panel.transform.Find(key) is not RectTransform rect)return;
                    rect.anchoredPosition=new Vector2(x,y);
                    rect.sizeDelta=new Vector2(w,h);
                }
                Fit(keys[i]+" Label",-237,250,38);
                Fit(keys[i]+" Slider",80,342,23);
                Fit(keys[i]+" Value",316,90,36);
                Fit("Value Badge "+i,316,94,38);
            }
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                StyleButton(button);
                if(button.targetGraphic is Image face)
                    Trim(face,button.name=="Close And Save"?Finish.Glass:button.name=="Reset Data"?Finish.Timber:Finish.Ink);
            }
            foreach (var slider in panel.GetComponentsInChildren<Slider>(true))
            {
                Surface(slider.GetComponent<Image>(), Track);
                Surface(slider.transform.Find("Background")?.GetComponent<Image>(), Track);
                if (slider.fillRect) {
                    var bar=slider.fillRect.GetComponent<Image>();
                    Surface(bar,Jade);
                    bar.color=slider.name.Contains("Music") ? new Color32(160,193,255,255) :
                        slider.name.Contains("Mouse") ? Gold : Color.white;
                }
                if (slider.handleRect) Surface(slider.handleRect.GetComponent<Image>(), Grip);
            }
            foreach (var text in panel.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                var mark=text.name switch {
                    "Master Label"=>OutpostGlyphs.Mark.Master,
                    "Music Label"=>OutpostGlyphs.Mark.Music,
                    "SFX Label"=>OutpostGlyphs.Mark.Impact,
                    "Mouse Label"=>OutpostGlyphs.Mark.Mouse,
                    _=>(OutpostGlyphs.Mark?)null
                };
                if(mark.HasValue && !text.transform.Find(mark.Value.ToString()))
                    SurvivorHudIcons.Attach(text,OutpostGlyphs.Get(mark.Value),27);
                bool accent = text.name == "Design Settings Title" || text.name.EndsWith(" Value", System.StringComparison.Ordinal);
                text.color = accent ? Gold : text.name.EndsWith(" Hint", System.StringComparison.Ordinal)
                    ? new Color32(186, 206, 181, 255) : Ink;
            }
        }

        private static void LayoutBindings(RectTransform controls)
        {
            for (int i = 0; i < 6; i++)
            {
                float y = 136 - 70 * (i % 4);
                Place("Action " + i, i < 4 ? -218 : 144, y, 204);
                Place("Binding " + i, i < 4 ? -66 : 293, y, 126);
            }
            Place("Controls Hint", 0, 213, 684);
            Place("Survivor Shortcuts", 174, -48, 332);
            Place("Status", 0, -172, 674);
            Place("Status Background", 0, -172, 700);
            Place("Reset Keys", -187, -264, 324);
            Place("Back", 187, -264, 324);
            Surface(controls.Find("Status Background")?.GetComponent<Image>(), Track);

            void Place(string name, float x, float y, float width)
            {
                if (controls.Find(name) is not RectTransform rect) return;
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
            }
        }

        internal static void StyleButton(Button button, bool punch = true)
        {
            if (button.targetGraphic is not Image face) return;
            Surface(face, Stone);
            if (button.name == "Close And Save") face.color = Selected;
            if (button.name == "Reset Data") face.color = new Color32(255, 122, 114, 255);
            var colors = ColorBlock.defaultColorBlock;
            colors.highlightedColor = Gold;
            colors.pressedColor = new Color32(165, 142, 109, 255);
            colors.selectedColor = Color.white;
            colors.fadeDuration = .08f;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = colors;
            if (punch && !button.TryGetComponent<SmoothButtonPunch>(out _))
                button.gameObject.AddComponent<SmoothButtonPunch>();
        }
    }
}
