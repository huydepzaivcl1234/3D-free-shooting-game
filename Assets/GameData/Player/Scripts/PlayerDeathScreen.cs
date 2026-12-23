using MiningSimulator.Ores;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    internal sealed class PlayerDeathScreen
    {
        readonly GameObject root;
        readonly DeathSpiralGraphic wipe;
        readonly RectTransform card;
        readonly TextMeshProUGUI title, shadow, revive, menu;
        readonly Button retry;
        readonly AudioSource sound;
        readonly GameMainMenu main;
        readonly UiPanelCoordinator panels;

        public PlayerDeathScreen(PlayerRespawn owner)
        {
            main = Object.FindAnyObjectByType<GameMainMenu>(FindObjectsInactive.Include);
            panels = Object.FindAnyObjectByType<UiPanelCoordinator>();
            root = new GameObject("Player death",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1100;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600,900);
            scaler.matchWidthOrHeight = .5f;
            var cover = Rect("Spiral", root.transform,0,0,0,0);
            cover.anchorMin = Vector2.zero;
            cover.anchorMax = Vector2.one;
            wipe = cover.gameObject.AddComponent<DeathSpiralGraphic>();
            wipe.raycastTarget = false;
            sound = root.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0;
            sound.priority = 12;
            sound.clip = Resources.Load<AudioClip>("PlayerDeathSpiral");
            var audio = Object.FindAnyObjectByType<MiningAudioManager>();
            if (audio) audio.RegisterSfxSource(sound, audio.AudioData ? audio.AudioData.PlayerDeathVolume : 1);
            card = Rect("Last stand", root.transform, 0,0,900,430);

            // Pixel heart split into two halves around a lightning-shaped crack.
            string[] heart = {".###...###.","#####.#####","####.######","###.#######",".###.#####.","..###.###..","...#.###...",".... .#...."};
            for (int row=0; row<heart.Length; row++)
            {
                for (int x=0; x<heart[row].Length; x++)
                {
                    if (heart[row][x]!='#') continue;
                    int first=x;
                    while (x+1<heart[row].Length && heart[row][x+1]=='#') ++x;
                    Box(card, (first+x-10)*4,184-row*8,(x-first+1)*8,8.2f, row<5 ? 0xff4845 : 0xb92937);
                }
            }
            Box(card,-24,174,12,5,0xffb38c);
            Box(card,22,174,12,5,0xffb38c);
            shadow = Label(card,0,34,1010,155,116,0x771628);
            title = Label(card,0,42,1010,155,116,0xff4845);
            retry = ActionButton(main ? -156 : 0,0x53dfa3,0x176a52,0x071c19,out revive);
            retry.onClick.AddListener(owner.RespawnNow);
            var back = ActionButton(156,0x414653,0x20222b,0xfff6df,out menu);
            back.gameObject.SetActive(main);
            back.onClick.AddListener(() => { if (main) main.OpenFromGameplay(); });
            MiningLocalization.LanguageChanged += Translate;
            Translate();
            card.gameObject.SetActive(false);
        }

        void Translate()
        {
            title.text = shadow.text = MiningLocalization.TextKey("DEATH_SPIRAL_TITLE","YOU DIED");
            revive.text = MiningLocalization.TextKey("DEATH_SPIRAL_REVIVE","RESPAWN");
            menu.text = MiningLocalization.TextKey("DEATH_SPIRAL_MENU","MAIN MENU");
        }

        static Color Tint(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        static RectTransform Rect(string name,Transform parent,float x,float y,float w,float h)
        {
            var r = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.sizeDelta = new Vector2(w,h);
            r.anchoredPosition = new Vector2(x,y);
            return r;
        }

        static Image Box(Transform parent,float x,float y,float w,float h,int rgb)
        {
            var img = Rect("Pixel",parent,x,y,w,h).gameObject.AddComponent<Image>();
            img.color = Tint(rgb);
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI Label(Transform parent,float x,float y,float w,float h,float size,int rgb)
        {
            var tmp = Rect("Caption",parent,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.fontStyle = FontStyles.Bold;
            tmp.fontSize = tmp.fontSizeMax = size;
            tmp.fontSizeMin = size * .58f;
            tmp.enableAutoSizing = true;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Tint(rgb);
            tmp.raycastTarget = false;
            return tmp;
        }

        Button ActionButton(float x,int color,int side,int ink,out TextMeshProUGUI label)
        {
            var r = Rect("Action",card,x,-113,288,78);
            Box(r,0,-8,272,78,side);
            Box(r,0,-8,288,62,side);
            var fill = Box(r,0,0,288,62,color);
            fill.raycastTarget = true;
            Box(fill.transform,0,0,272,78,color);
            var lip = Box(fill.transform,0,36,268,4,0xffffff);
            lip.color = new Color(1,1,1,.25f);
            label = Label(fill.transform,0,0,254,64,32,ink);
            var button = r.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = new Color(.91f,.91f,.91f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(.69f,.69f,.69f);
            colors.fadeDuration = .055f;
            button.colors = colors;
            return button;
        }

        internal void StartSound() { if (sound.clip) sound.Play(); }
        internal void SetVisible(bool visible) => root.SetActive(visible);
        internal void Draw(float time)
        {
            wipe.SetTime(time);
            if (time < DeathSpiralGraphic.Duration) return;
            if (!card.gameObject.activeSelf) card.gameObject.SetActive(true);
            float t = Mathf.Clamp01((time - DeathSpiralGraphic.Duration) / .28f);
            float q = 1 - t;
            card.localScale = Vector3.one * (1 - .16f * q*q*q + .24f * t*q*q);
            card.anchoredPosition = Vector2.down * (10*q*q);
        }

        internal void Input()
        {
            if (MenuSceneHandoff.InTransition || (!CoopRoom.Playing && panels && panels.BlocksGameplay)) return;
            if (Keyboard.current?.rKey.wasPressedThisFrame == true) retry.onClick.Invoke();
        }

        internal void Close()
        {
            MiningLocalization.LanguageChanged -= Translate;
            if (root) { root.SetActive(false); Object.Destroy(root); }
        }
    }

}
