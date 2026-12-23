using System.Collections.Generic;
using MiningSimulator.Ores;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorDailyLoot
    {
        private enum PhoneState : byte { None, Confirm, Dialing, Connected }
        private PhoneState phoneState;
        private KitePhoneBoothData phoneData;
        private readonly List<Transform> phoneBooths = new();
        internal IReadOnlyList<Transform> PhoneBooths => phoneBooths;
        private int placedPhoneSeed;
        private bool placedPhones;
        private double callStarted;
        private float nextDecline;
        private AudioSource phoneSpeaker;
        private RectTransform route;
        private Image[] routeLights;
        private string lastPhoneText, phoneLanguage;
        private int lastPhoneValue = -1;
        private int lastPhoneStatus = -1;
        private const float CourierRestSeconds = 60f;

        private int CallPrice => phoneData.PriceAt(progress.phoneCalls);
        private bool CourierBusy => flight != Flight.Wander || progress.courierCooldown > 0f;

        private void ClearPhones()
        {
            foreach (var booth in phoneBooths)
                if (booth) { booth.gameObject.SetActive(false); Destroy(booth.gameObject); }
            phoneBooths.Clear();
            placedPhones = false;
        }

        // No per-booth scans or MonoBehaviours. Reuse the map's reserved flat-spot system.
        private void PlacePhones()
        {
            if (!phoneData || !phoneData.boothPrefab || !island || !island.HasLayout ||
                !mapFeatures || !mapFeatures.PopulationReady || progress.day < 0 ||
                RunCheckpoint.IsRestoring) return;
            if (placedPhones && placedPhoneSeed == island.Seed) return;
            var grid = WorldNavigationGrid.Instance;
            if (grid && !grid.HasBaked) return;
            ClearPhones();
            placedPhones = true;
            placedPhoneSeed = island.Seed;
            int desired = Mathf.Clamp(phoneData.boothsPerMap, 0, 32);
            if (desired == 0) return;

            var points = new List<Vector3>(80);
            mapFeatures.CaptureLootPositions(points);
            Vector3 origin = island.Center;
            const float pad = 1.85f;
            bool Valid(Vector3 p) =>
                Horizontal(p, origin) > 36f && island.IsOnConnectedGround(p) &&
                MapFeaturePopulator.HasLootClearance(points, p, 5f) &&
                (!grid || (!grid.IsPortalSpawnExcluded(p, pad) && grid.IsCapsulePlacementClear(p, 1.1f, 3.2f))) &&
                !Physics.CheckBox(p + Vector3.up * 1.7f, new Vector3(1.05f, 1.50f, 1.05f),
                    Quaternion.identity, flightLayers, QueryTriggerInteraction.Ignore);

            if (progress.phoneSeed != island.Seed || progress.phoneSpots == null)
            {
                progress.phoneSeed = island.Seed;
                progress.phoneSpots = new List<Vector3>(desired);
            }
            bool Spaced(Vector3 p) => Valid(p) && mapFeatures.FitsInteractablePlacement(points, p, origin);
            for (int i = 0; i < desired; i++)
            {
                Vector3 point;
                bool saved = progress.phoneSpots.Count > i;
                if (!saved || !island.TryGetFlatSupport(progress.phoneSpots[i], pad, out point, out _) ||
                    !Valid(point))
                {
                    if (!island.TryGetFlatSpot(0, island.MaxTier, pad, 6f, Spaced, out point, out _) &&
                        !island.TryGetFlatSpot(0, island.MaxTier, pad, 5f, Valid, out point, out _)) break;
                    if (saved) progress.phoneSpots[i] = point;
                    else progress.phoneSpots.Add(point);
                }
                var rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(origin - point, Vector3.up));
                var model = Instantiate(phoneData.boothPrefab, point, rotation, transform);
                phoneBooths.Add(model.transform);
                points.Add(point);
            }
            if (phoneBooths.Count != desired)
                Debug.LogWarning($"Kite: {phoneBooths.Count}/{desired} safe, reachable phone pads on this island.",this);
            Save();
        }

        internal Transform NearbyPhone()
        {
            if (phoneBooths.Count == 0 || !phoneData || !kite || !RewardPlayer || !cards.CanCollect ||
                Time.timeScale <= 0f || saveBlocked || RunCheckpoint.IsRestoring) return null;
            Vector3 point = RewardPlayer.transform.position;
            float range = Mathf.Max(1.5f,phoneData.interactionRange);
            float best = range * range;
            Transform nearest = null;
            foreach (var booth in phoneBooths)
            {
                if (!booth || Mathf.Abs(point.y - booth.position.y) > 1.9f) continue;
                float d = Horizontal(point,booth.position);
                if (d > best) continue;
                best = d;
                nearest = booth;
            }
            return nearest;
        }

        internal string PhonePrompt()
        {
            int status = flight != Flight.Wander ? 2 : progress.courierCooldown > 0 ? 1 : 0;
            int value = status == 0 ? CallPrice : Mathf.CeilToInt(progress.courierCooldown);
            string language = MiningLocalization.CurrentLanguageName;
            if (lastPhoneStatus == status && lastPhoneValue == value && language == phoneLanguage) return lastPhoneText;
            lastPhoneStatus = status;
            lastPhoneValue = value;
            phoneLanguage = language;
            return lastPhoneText = status switch
            {
                2 => MiningLocalization.Text("Kite is busy", "Kite đang bận"),
                1 => $"Kite · {value}s",
                _ => MiningLocalization.Text($"[E] Call Kite · {value}", $"[E] Gọi Kite · {value}")
            };
        }

        private void OpenPhone()
        {
            interactionFrame = Time.frameCount;
            if (CourierBusy || !wallet || !pickups || !cards.CanCollect || !phoneData) return;
            if (!PrepareCourierPanel()) return;
            phoneState = PhoneState.Confirm;
            SetCourierDisplay(true);
            offerTitle.text = MiningLocalization.Text("KITE RELAY", "TRẠM KITE");
            offerDetails.text = MiningLocalization.Text("Delivery orders cost extra.", "Phí đặt rương tính riêng.");
            offerPrice.text = MiningLocalization.Text($"Call Kite · {CallPrice} gold", $"Gọi Kite · {CallPrice} xu");
            purchase.interactable = true; // Let an insufficient-funds click give audible feedback.
            PresentCourierPanel();
        }

        private void DeclinePhone(string reason)
        {
            offerDetails.text = reason;
            offerDetails.color = new Color32(255,152,111,255);
            if (Time.unscaledTime < nextDecline) return;
            nextDecline = Time.unscaledTime + .45f;
            PlayPhoneClip(phoneData.declined);
        }

        private void PlayPhoneClip(AudioClip clip)
        {
            if (!clip || !courierAudio) return;
            if (!phoneSpeaker)
            {
                var channel = new GameObject("Kite telephone");
                channel.transform.SetParent(transform, false);
                phoneSpeaker = channel.AddComponent<AudioSource>();
                phoneSpeaker.playOnAwake = false;
                phoneSpeaker.ignoreListenerPause = true;
                courierAudio.RegisterSfxSource(phoneSpeaker, .65f);
            }
            phoneSpeaker.Stop();
            phoneSpeaker.clip = clip;
            phoneSpeaker.loop = phoneState == PhoneState.Dialing;
            phoneSpeaker.Play();
        }

        private void DialKite()
        {
            if (phoneState != PhoneState.Confirm) return;
            if (!wallet || !kite || CourierBusy || !pickups || GameSave.SuppressWrites || !GameSave.Store.Writable ||
                saveBlocked || RunCheckpoint.IsRestoring || !HasSupportChestReward || !HasSupportChestRewardStock())
            {
                DeclinePhone(MiningLocalization.Text("Kite unavailable", "Kite chưa sẵn sàng"));
                return;
            }
            if (!wallet.TrySpend(CallPrice))
            {
                DeclinePhone(MiningLocalization.Text("Not enough gold", "Không đủ xu"));
                return;
            }
            // The fee buys the call only. Reserve Kite immediately, even if the player declines the order.
            phoneState = PhoneState.Dialing;
            if (progress.phoneCalls < int.MaxValue) progress.phoneCalls++;
            progress.courierCooldown = CourierRestSeconds;
            EnsureCourierQuote(AvailableCount(order.Length));
            Save();
            GameSaveHost.RequestCheckpoint();
            callStarted = Time.realtimeSinceStartupAsDouble;
            PlayPhoneClip(phoneData.ringback);
            purchase.gameObject.SetActive(false);
            cancel.gameObject.SetActive(false);
            SetCourierDisplay(true);
            offerTitle.text = MiningLocalization.Text("CALLING KITE", "ĐANG GỌI KITE");
            offerDetails.text = MiningLocalization.Text("Connecting...", "Đang kết nối...");
            if (!route) route = SurvivorChestRewardPanel.BuildPhoneRoute(offerDetails.transform.parent, out routeLights);
            route.gameObject.SetActive(true);
            TickPhone();
        }

        private bool HasSupportChestRewardStock() =>
            HasCourierQuote ? AvailableCount(offerCount) == offerCount : AvailableCount(1) > 0;

        private void TickPhone()
        {
            float elapsed = (float)(Time.realtimeSinceStartupAsDouble - callStarted);
            float duration = Mathf.Max(.25f, phoneData.callDuration);
            if (elapsed < duration)
            {
                float head = elapsed / duration * routeLights.Length;
                for (int i = 0; i < routeLights.Length; i++)
                {
                    float distance = head - i;
                    routeLights[i].color = distance < 0f ? new Color32(48, 74, 85, 255) :
                        distance < 1f ? new Color32(255, 216, 106, 255) : new Color32(100, 241, 222, 255);
                    routeLights[i].rectTransform.localScale = new Vector3(1f,
                        1f + .6f * Mathf.Max(0f, 1f - Mathf.Abs(distance)), 1f);
                }
                return;
            }
            // Same modal owner throughout the handoff: no resume between the ring and Order.
            EndPhonePresentation();
            phoneState = PhoneState.Connected;
            PopulateCourierOffer();
            EventSystem.current?.SetSelectedGameObject(purchase.interactable ? purchase.gameObject : cancel.gameObject);
            if (courierAudio) courierAudio.PlayKiteGreeting();
        }

        private void EndPhonePresentation()
        {
            if (phoneSpeaker) phoneSpeaker.Stop();
            if (route) route.gameObject.SetActive(false);
            if (purchase) purchase.gameObject.SetActive(true);
            if (cancel) cancel.gameObject.SetActive(true);
        }
    }

    public sealed partial class SurvivorChestRewardPanel
    {
        internal static RectTransform BuildPhoneRoute(Transform parent, out Image[] lamps)
        {
            var strip = MakeImage(parent, "Kite connection", new Vector2(83,-130), new Vector2(425,56),
                new Color32(10, 21, 31, 255));
            lamps = new Image[15];
            for (int i = 0; i < lamps.Length; i++)
                lamps[i] = MakeImage(strip.transform, "Signal", new Vector2((i-7)*26f,0),
                    new Vector2(19,22), new Color32(48,74,85,255));
            return strip.rectTransform;
        }
    }
}
