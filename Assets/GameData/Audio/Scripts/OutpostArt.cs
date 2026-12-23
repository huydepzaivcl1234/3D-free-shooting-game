using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal enum OutpostSceneArt { Wardrobe, Sound, Shrine, Vault, Grimoire, Delivery }

    internal enum OutpostStage { Shrine, Vault, Wardrobe, Mixer, Counter, Manuscript }

    internal static class OutpostArt
    {
        private static readonly Sprite[] tiles=new Sprite[6];

        private static readonly Sprite[] stages = new Sprite[6];

        internal static Image Stage(Transform parent, OutpostStage kind, float width, float height,
            float x = 0, float y = 0)
        {
            int i = (int)kind;
            if (!stages[i])
            {
                var texture = Resources.Load<Texture2D>("OutpostStages");
                int w = texture.width / 3, h = texture.height / 2;
                var cell = new Rect(i % 3 * w + 2, (1 - i / 3) * h + 2, w - 4, h - 4);
                // Keep the corners and the crescent intact across the wide draft canvas.
                var border = kind == OutpostStage.Manuscript ? new Vector4(86, 66, 86, 66) : Vector4.zero;
                stages[i] = Sprite.Create(texture, cell, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect, border);
                stages[i].name = kind.ToString();
            }
            var image = new GameObject(kind + " backdrop", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.SetAsFirstSibling();
            image.rectTransform.sizeDelta = new Vector2(width, height);
            image.rectTransform.anchoredPosition = new Vector2(x, y);
            image.sprite = stages[i];
            image.raycastTarget = false;
            if (kind == OutpostStage.Manuscript)
            {
                image.type = Image.Type.Tiled;
                image.pixelsPerUnitMultiplier = 1.52f;
            }
            return image;
        }

        internal static Sprite Get(OutpostSceneArt id)
        {
            int n=(int)id;
            if(tiles[n])return tiles[n];
            var atlas=Resources.Load<Texture2D>("OutpostArt");
            int w=atlas.width/3,h=atlas.height/2;
            var rect=new Rect(n%3*w+1,(1-n/3)*h+1,w-2,h-2);
            var tile=Sprite.Create(atlas,rect,Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            tile.name=id.ToString();
            tiles[n]=tile;
            return tile;
        }

        internal static Image Put(Transform parent,OutpostSceneArt id,float x,float y,float size)
        {
            var img=new GameObject(id.ToString(),typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            img.rectTransform.SetParent(parent,false);
            img.rectTransform.anchoredPosition=new Vector2(x,y);
            img.rectTransform.sizeDelta=Vector2.one*size;
            img.sprite=Get(id);
            img.raycastTarget=false;
            return img;
        }
    }
}
