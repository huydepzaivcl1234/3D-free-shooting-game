using UnityEngine;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    // One canvas mesh for the flash, dimmer and entire clockwise wipe.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DeathSpiralGraphic : MaskableGraphic
    {
        const int Columns = 12, Rows = 7;
        const float Step = .028f, StartTime = 1.03f;
        internal const float Duration = StartTime + Columns * Rows * Step + .22f;
        static readonly Vector2Int[] Order = MakeOrder();
        float elapsed;

        static Vector2Int[] MakeOrder()
        {
            var order = new Vector2Int[Columns * Rows];
            int i = 0, left = 0, right = Columns - 1, top = 0, bottom = Rows - 1;
            while (left <= right && top <= bottom)
            {
                for (int x = left; x <= right; x++) order[i++] = new(x, top);
                top++;
                for (int y = top; y <= bottom; y++) order[i++] = new(right, y);
                right--;
                if (top <= bottom)
                    for (int x = right; x >= left; x--) order[i++] = new(x, bottom);
                bottom--;
                if (left <= right)
                    for (int y = bottom; y >= top; y--) order[i++] = new(left, y);
                left++;
            }
            return order;
        }

        internal void SetTime(float time)
        {
            elapsed = time;
            SetVerticesDirty();
        }

        static void Quad(VertexHelper vh, float x, float y, float w, float h, Color color)
        {
            int k = vh.currentVertCount;
            vh.AddVert(new Vector3(x,y),color,Vector2.zero);
            vh.AddVert(new Vector3(x,y+h),color,Vector2.up);
            vh.AddVert(new Vector3(x+w,y+h),color,Vector2.one);
            vh.AddVert(new Vector3(x+w,y),color,Vector2.right);
            vh.AddTriangle(k,k+1,k+2);
            vh.AddTriangle(k,k+2,k+3);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (elapsed >= Duration)
            {
                Quad(vh,r.x,r.y,r.width,r.height,Color.black);
                return;
            }
            float flash = Mathf.Clamp01(1f - elapsed / .19f);
            Quad(vh,r.x,r.y,r.width,r.height,new Color(.90f * flash,.025f,.04f,.14f + .23f * flash));
            float w = r.width / Columns, h = r.height / Rows;
            for (int i = 0; i < Order.Length; ++i)
            {
                float age = elapsed - StartTime - (i + 1) * Step;
                if (age < 0) break;
                float scale = Mathf.Lerp(.72f,1f,age / .09f);
                float x = r.x + (Order[i].x + .5f) * w;
                float y = r.yMax - (Order[i].y + .5f) * h;
                float width = (w + 2) * scale, height = (h + 2) * scale;
                float edge = 2 * Mathf.Clamp01(1 - age / .085f);
                if (edge > 0)
                    Quad(vh,x-width/2,y-height/2,width,height,new Color(.42f,.43f,.46f));
                Quad(vh,x-width/2+edge,y-height/2+edge,width-2*edge,height-2*edge,Color.black);
            }
        }
    }
}
