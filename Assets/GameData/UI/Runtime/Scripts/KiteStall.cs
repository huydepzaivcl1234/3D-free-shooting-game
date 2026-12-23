using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    // Silhouette in the 960 x 540 artwork. Keep the animated menu visible around the stall.
    internal sealed class KiteStall : RawImage
    {
        private static readonly Vector3[] Rows = {
            new(17,629,630),new(22,600,663),new(30,577,683),new(46,555,700),
            new(48,509,750),new(56,497,760),new(57,408,848),new(63,381,874),
            new(71,360,898),new(83,344,914),new(99,330,927),new(115,322,934),
            new(123,313,942),new(136,313,942),new(149,340,914),new(153,346,909),
            new(196,346,909),new(201,342,917),new(217,335,926),new(219,339,923),
            new(260,339,923),new(263,334,927),new(278,342,919),new(281,345,916),
            new(343,345,916),new(346,337,923),new(360,329,930),new(382,329,930),
            new(383,316,943),new(391,308,949),new(408,308,949),new(410,318,940),
            new(434,318,937),new(451,318,915),new(457,318,898),new(461,305,902),
            new(473,314,902),new(478,347,897)
        };

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (int i = 0; i < Rows.Length; i++)
            {
                var row = Rows[i];
                Edge(row.y,row.x);
                Edge(row.z,row.x);
                if (i == 0) continue;
                int n = i*2;
                vh.AddTriangle(n-2,n-1,n);
                vh.AddTriangle(n,n-1,n+1);
            }
            void Edge(float x, float y)
            {
                // The upper canopy projects forward beyond the display case.
                float projection = 1 + .034f * Mathf.Clamp01((155-y)/44);
                vh.AddVert(new Vector3((628+(x-628)*projection-480)*2,(270-y)*2,0),
                    color,new Vector2(x/960,1-y/540));
            }
        }
    }
}
