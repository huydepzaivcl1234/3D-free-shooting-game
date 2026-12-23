using TMPro;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        private sealed partial class SupplyBay
        {
            private RectTransform readout;
            private TMP_Text coinsNow, coinsAfter, gemsNow, gemsAfter;
            private readonly RectTransform[] pointers = new RectTransform[6];

            private void BuildExchangeReadout()
            {
                readout = Rect(stage, "Wallet preview", 338, 774, 510, 118);
                Box(readout,"Recess",255,59,510,118,new Color32(7,22,27,236));
                Box(readout,"Divider",255,59,462,2,new Color32(54,80,83,255));
                void Row(bool gem, int y, out TMP_Text current, out TMP_Text projected)
                {
                    Icon(readout,40,y,39,owner.ShopCurrency(gem));
                    current = Label(readout,151,y,163,44,31,Cream);
                    projected = Label(readout,383,y,197,44,34,gem ? Aqua : Brass);
                    Icon(readout,255,y,35,glyphs["Forward"]);
                }
                Row(true,31,out gemsNow,out gemsAfter);
                Row(false,87,out coinsNow,out coinsAfter);
            }

            private void ShowExchange(CoinPack pack)
            {
                float money = shop.wallet.CurrentMoney, gems = shop.wallet.CurrentGems;
                bool shortfall = gems < pack.GemCost;
                // This readout compares exact amounts. Compact wallet rounding can hide small costs.
                string Amount(float n)
                {
                    string number = n.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture);
                    return MiningLocalization.IsEnglish ? number : number.Replace(',', ' ').Replace('.', ',').Replace(' ', '.');
                }
                gemsNow.text = Amount(gems);
                coinsNow.text = Amount(money);
                gemsAfter.color = shortfall ? new Color32(255,154,120,255) : Aqua;
                gemsAfter.text = shortfall ? F("MISSING","Need {0} more",Amount(pack.GemCost-gems)) : Amount(gems-pack.GemCost);
                coinsAfter.text = shortfall ? Amount(money) : Amount(money+pack.Coins);
                name.text = confirming ? F("SPEND","Spend {0} gems?",pack.GemCost) : pack.DisplayName;
                action.interactable = !shop.spinning && !shortfall;
                if(shortfall)
                {
                    Finish((UnityEngine.UI.Image)action.targetGraphic,"Stone");
                    tradeIcon.sprite = owner.ShopCurrency(true);
                }
                Set(action, confirming && !shortfall ? L("MENU_CONFIRM","CONFIRM") : F("BUY","BUY  •  {0}",pack.Price));
            }

            private void AddShelfCursor(UnityEngine.UI.Button slot, RectTransform parent, int index)
            {
                var pointer = pointers[index] = Rect(parent,"Selected",135,214,242,18);
                foreach (int side in new[]{-1,1})
                {
                    var jewel = Box(pointer,"Stud",121+side*101,9,15,15,Brass);
                    jewel.rectTransform.localRotation = Quaternion.Euler(0,0,45);
                }
                var cursor = Box(parent,"Focus",135,169,148,6,Color.white);
                slot.targetGraphic = cursor;
                var palette = slot.colors;
                palette.normalColor = palette.disabledColor = Color.clear;
                palette.highlightedColor = palette.selectedColor = Aqua;
                palette.pressedColor = Brass;
                palette.fadeDuration = .10f;
                slot.colors = palette;
            }
        }
    }
}
