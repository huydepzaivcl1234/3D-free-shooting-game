using GameData.Player.Script;
using UnityEngine;
using TMPro;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    internal enum ForestShrineKind { Charge, Greed, Challenge, Bloody, Succ, Lantern }

    [DisallowMultipleComponent]
    public sealed class SupportUpgradePillar : MonoBehaviour
    {
        private const int RingSegments = 48;
        internal const float LegacySizeMultiplier = 1.5f;

        [SerializeField] private LanternPillarSettings settings;
        [SerializeField, Min(.5f)] private float activationRadius = 4f;
        [SerializeField, Min(.1f)] private float chargeSeconds = 3f;
        [SerializeField] private Material ringMaterial;
        [SerializeField] private MeshRenderer lantern;
        [SerializeField, Min(0)] private int emissiveMaterialIndex = 1;

        internal LanternPillarSettings Settings => settings;
        internal bool IsClaimed => claimed;
        internal float Radius => Mathf.Max(.5f, settings ? settings.activationRadius : activationRadius);
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color InactiveColor = new(.96f, .71f, .35f, .7f);
        private static readonly Color ReadyColor = new(1f, .83f, .35f);
        private static readonly Color ClaimedColor = new(.42f, .58f, .52f, .72f);

        private CharacterHealth player;
        private MonsterSpawnZone stage;
        private UiPanelCoordinator coordinator;
        private GameMainMenu menu;
        private PlayerSupportUpgrades upgrades;
        private PlayerStats stats;
        private SurvivorDailyLoot lanternLoot;

        private MaterialPropertyBlock lanternProperties;
        private MaterialPropertyBlock flashProperties;
        private MeshRenderer shrineModel, shockwave, chargeRing;
        private Mesh terrainChargeRing;
        private MaterialPropertyBlock chargeProperties;
        private int drawnCharge = -1;
        private float feedbackUntil;
        private bool golden;
        internal ForestShrineKind Kind { get; private set; }
        internal int ChargePercent { get; private set; }
        internal bool ChargesOnEnter => Kind is ForestShrineKind.Charge or ForestShrineKind.Lantern;
        private Color ShrineColor => Kind != ForestShrineKind.Charge ? InactiveColor : golden ? new Color(1f, .84f, .24f, .95f) : InactiveColor;
        private string saveKey;
        private Camera view;
        private TextMeshPro chargeLabel;
        private float chargeLabelHeight, chargeLabelOffset;
        private int lastDisplayedPercent = -1;
        private static readonly string[] PercentStrings = BuildPercentStrings();

        private static string[] BuildPercentStrings()
        {
            var labels = new string[101];
            for (int i = 0; i < labels.Length; i++)
                labels[i] = i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
            return labels;
        }
        private LineRenderer groundRing, chargeTrack, chargeFill;
        private readonly Vector3[] arc = new Vector3[RingSegments + 1];
        private float elapsed, chargeCenterHeight;
        private bool claimed;
        internal bool NeedsActivation => !claimed && !ChargesOnEnter;
        private AudioSource chargeSound;
        private bool chargeSoundPlaying;

        internal void Initialize(IProceduralArena arena, int slot, CharacterHealth player,
            MonsterSpawnZone stage, UiPanelCoordinator coordinator, GameMainMenu menu, ForestShrineKind kind = ForestShrineKind.Charge,
            LanternPillarSettings tuning = null)
        {
            this.player = player;
            this.stage = stage;
            this.coordinator = coordinator;
            this.menu = menu;
            Kind = kind;
            if (tuning) settings = tuning;
            saveKey = MakeSaveKey(arena.Seed, slot);
            stats = player ? player.GetComponent<PlayerStats>() : null;
            golden = kind == ForestShrineKind.Charge &&
                new System.Random(unchecked(arena.Seed * 397 ^ slot * 7919)).NextDouble() <
                Mathf.Clamp(.1f + (stats ? stats.LuckBonus : 0f) * .1f, .1f, .35f);
            if (kind == ForestShrineKind.Charge && transform.childCount > 0)
            {
                var child = transform.GetChild(0);
                chargeRing = child.GetComponent<MeshRenderer>();
                if (chargeRing && chargeRing.sharedMaterial && chargeRing.sharedMaterial.HasProperty("_Progress"))
                {
                    FitChargeRingToTerrain(arena, child);
                    chargeProperties = new MaterialPropertyBlock();
                    if (golden) chargeProperties.SetColor("_Tint",new Color(2.5f,1.4f,.11f,.95f));
                    DrawGroundCharge(0);
                }
                else chargeRing = null;
            }
            lanternProperties = new MaterialPropertyBlock();
            shrineModel = GetComponent<MeshRenderer>();
            if (ChargesOnEnter) BuildChargeNumber();
            if (kind == ForestShrineKind.Lantern && player)
                lanternLoot = FindAnyObjectByType<SurvivorDailyLoot>(FindObjectsInactive.Include);
            if (kind is ForestShrineKind.Greed or ForestShrineKind.Challenge)
                flashProperties = new MaterialPropertyBlock();
            if (kind == ForestShrineKind.Succ || !ringMaterial) return;

            groundRing = CreateLine("Activation radius", golden ? .18f : .12f, ShrineColor);
            groundRing.positionCount = RingSegments;
            groundRing.loop = true;
            groundRing.useWorldSpace = true;
            for (int i = 0; i < RingSegments; ++i)
            {
                float angle = i * (2f * Mathf.PI / RingSegments);
                Vector3 point = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Radius;
                groundRing.SetPosition(i, GroundRingPoint(arena, point, .075f));
            }

            float diameter = settings ? Mathf.Max(.1f, settings.progressDiameter) : .88f * Mathf.Abs(transform.lossyScale.x);
            float heightFraction = settings ? Mathf.Clamp01(settings.progressHeight) : .52f;
            chargeCenterHeight = lantern
                ? Mathf.Lerp(lantern.bounds.min.y, lantern.bounds.max.y, heightFraction) - transform.position.y
                : 1.12f * Mathf.Abs(transform.lossyScale.y);

            chargeTrack = CreateLine("Charge track", diameter * .04f, new Color(.12f, .08f, .05f, .95f));
            chargeTrack.useWorldSpace = true;
            chargeTrack.loop = true;
            chargeTrack.positionCount = RingSegments;
            chargeFill = CreateLine("Charge progress", diameter * .065f, ReadyColor);
            chargeFill.useWorldSpace = true;
            for (int i = 0; i <= RingSegments; ++i)
            {
                float angle = i * (2f * Mathf.PI / RingSegments);
                arc[i] = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f) * (diameter * .5f);
            }
            ShowCharge(false);
        }

        private void FitChargeRingToTerrain(IProceduralArena arena, Transform ring)
        {
            if (!ring.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;

            terrainChargeRing = Instantiate(filter.sharedMesh);
            var vertices = terrainChargeRing.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 point = ring.TransformPoint(vertices[i]);
                vertices[i] = ring.InverseTransformPoint(GroundRingPoint(arena, point, .12f));
            }
            terrainChargeRing.vertices = vertices;
            terrainChargeRing.RecalculateBounds();
            filter.sharedMesh = terrainChargeRing;
        }

        private Vector3 GroundRingPoint(IProceduralArena arena, Vector3 point, float lift)
        {
            bool sampled = arena.TrySample(point, out var ground, out var normal);
            point.y = ResolveGroundRingHeight(transform.position.y, sampled, ground.y, normal.y) + lift;
            return point;
        }

        // Nearby plateau samples are visible through the same XZ lookup; they are not the shrine floor.
        internal static float ResolveGroundRingHeight(float baseY, bool sampled, float sampleY, float up)
            => sampled && up >= .707f && Mathf.Abs(sampleY - baseY) <= .55f ? sampleY : baseY;

        private void OnDisable() => StopChargeSound();

        private void OnDestroy()
        {
            if (terrainChargeRing) Destroy(terrainChargeRing);
        }

        internal void BindShockwave(GameObject ring)
        {
            if (!ring) return;
            var wave = Instantiate(ring, transform);
            wave.name = "Challenge activation shockwave";
            shockwave = wave.GetComponent<MeshRenderer>();
            if (shockwave) shockwave.enabled = false;
        }

        private void TickFeedback()
        {
            if (feedbackUntil <= 0f) return;
            float remaining = Mathf.Clamp01((feedbackUntil-Time.time)/.55f);
            if (shrineModel && Kind == ForestShrineKind.Greed)
            {
                flashProperties.SetColor("_EmissionColor",Color.white * Mathf.Lerp(3.1f,8f,remaining));
                shrineModel.SetPropertyBlock(flashProperties);
            }
            if (shockwave)
            {
                shockwave.enabled = remaining > 0f;
                shockwave.transform.localScale = Vector3.one * (Mathf.Lerp(.23f,1.3f,1f-remaining) / transform.lossyScale.x);
                flashProperties.SetColor("_Tint", new Color(.95f,.18f,2f,remaining));
                shockwave.SetPropertyBlock(flashProperties);
            }
            if (remaining <= 0f) feedbackUntil = 0f;
        }

        internal static string MakeSaveKey(int seed, int slot) =>
            System.FormattableString.Invariant($"lantern:{seed}:{slot}");

        private LineRenderer CreateLine(string label, float width, Color color)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = ringMaterial;
            line.useWorldSpace = false;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return line;
        }

        internal void TickInteraction(bool interact)
        {
            if (saveKey == null || !player)
            {
                StopChargeSound();
                return;
            }
            TickFeedback();
            RefreshChargeNumber();

            Vector3 offset = player.transform.position - transform.position;
            float horizontalDistance = offset.x * offset.x + offset.z * offset.z;
            bool near = horizontalDistance <= Radius * Radius && Mathf.Abs(offset.y) <= 2f;
            bool restoring = RunCheckpoint.IsRestoring || (stage && stage.IsRestoringWorld);
            bool live = !restoring && player.isActiveAndEnabled && player.Health > 0f && Time.deltaTime > 0f &&
                (!coordinator || !coordinator.BlocksGameplay) && (!menu || !menu.IsOpen);
            if (groundRing) groundRing.enabled = !claimed && horizontalDistance <= 28f * 28f && Mathf.Abs(offset.y) <= 7f;

            if (restoring)
            {
                ResetCharge();
                return;
            }

            if (live)
            {
                if (!upgrades) upgrades = PlayerSupportUpgrades.For(player);
                if (upgrades) SetClaimed(upgrades.HasClaimedPillar(saveKey));
            }

            if (player.Health <= 0f) { ResetCharge(); return; }
            if (!near)
            {
                StopChargeSound();
                if (live) elapsed = Mathf.Max(0f, elapsed - Time.deltaTime * .5f);
                ChargePercent = claimed ? 100 : Mathf.Clamp(Mathf.FloorToInt(elapsed / ChargeSeconds * 100f),0,100);
                DrawGroundCharge(ChargePercent);
                ShowCharge(false);
                return;
            }
            if (!live || !upgrades || claimed)
            {
                StopChargeSound();
                return;
            }
            if (!ChargesOnEnter)
            {
                if (interact && stage && stage.TryActivateForestShrine(Kind, transform.position))
                {
                    upgrades.MarkPillarClaimed(saveKey);
                    if (flashProperties != null) feedbackUntil = Time.time + .55f;
                    SetClaimed(true);
                    MonsterSpawnZone.CaptureWorldsIfDue(force: true);
                }
                return;
            }
            elapsed = Mathf.Min(ChargeSeconds, elapsed + Time.deltaTime);
            float progress = Mathf.Clamp01(elapsed / ChargeSeconds);
            ChargePercent = Mathf.FloorToInt(progress * 100f);
            DrawGroundCharge(ChargePercent);
            if (progress < 1f)
            {
                DrawCharge(progress);
                PlayChargeSound(progress);
                return;
            }

            StopChargeSound();
            if (Kind == ForestShrineKind.Charge)
            {
                if (upgrades.CanReceiveReward && SurvivorChestRewardPanel.ShowShrine(coordinator, this, stats, golden))
                    ShowCharge(false);
                return;
            }

            if (lanternLoot && lanternLoot.TryGrantLanternReward(upgrades, saveKey))
            {
                SetClaimed(true);
                GameSaveHost.RequestCheckpoint();
            }
            ResetCharge();
        }

        internal bool TryResolveChargeShrine(SurvivorUpgradeId stat, int amount)
        {
            if (Kind != ForestShrineKind.Charge || claimed || ChargePercent != 100 ||
                !upgrades || !upgrades.CanReceiveReward || upgrades.HasClaimedPillar(saveKey)) return false;
            if (amount > 0 && (!stats || !stats.GrantShrineBoon(stat, amount, golden))) return false;
            upgrades.MarkPillarClaimed(saveKey);
            SetClaimed(true);
            ResetCharge();
            GameSaveHost.RequestCheckpoint();
            return true;
        }

        private void PlayChargeSound(float progress)
        {
            if (!isActiveAndEnabled || AudioListener.pause)
            {
                StopChargeSound();
                return;
            }

            bool isLantern = Kind == ForestShrineKind.Lantern;
            if (!chargeSound)
            {
                var audio = FindAnyObjectByType<MiningAudioManager>();
                if (!audio || !audio.AudioData) return;
                var clip = Resources.Load<AudioClip>(isLantern
                    ? "SurvivorLanternCharge" : "SurvivorShrineCharge");
                if (!clip) return;

                chargeSound = gameObject.AddComponent<AudioSource>();
                chargeSound.playOnAwake = false;
                chargeSound.loop = true;
                chargeSound.clip = clip;
                audio.RegisterWorldSfxSource(chargeSound, isLantern ? .40f : .32f);
            }

            chargeSound.pitch = isLantern ? 1f : Mathf.Lerp(.86f, 1.12f, progress);
            if (chargeSoundPlaying) return;
            chargeSound.Play();
            chargeSoundPlaying = true;
        }

        internal void StopChargeSound()
        {
            if (!chargeSoundPlaying) return;
            if (chargeSound) chargeSound.Stop();
            chargeSoundPlaying = false;
        }

        private void ResetCharge()
        {
            StopChargeSound();
            elapsed = 0f;
            ChargePercent = claimed ? 100 : 0;
            DrawGroundCharge(ChargePercent);
            ShowCharge(false);
        }

        private void BuildChargeNumber()
        {
            var number = new GameObject("Charge percentage");
            number.transform.SetParent(transform,false);
            chargeLabel = number.AddComponent<TextMeshPro>();
            chargeLabel.font = TMP_Settings.defaultFontAsset;
            chargeLabel.alignment = TextAlignmentOptions.Center;
            chargeLabel.fontSize = 35f;
            chargeLabel.color = golden ? new Color(1f,.84f,.29f) : new Color(.62f,1f,1f);
            chargeLabel.rectTransform.sizeDelta = new Vector2(15f,6f);
            number.transform.localScale = Vector3.one * (.12f / transform.lossyScale.x);
            var renderer = number.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (shrineModel)
            {
                var bounds = shrineModel.bounds;
                chargeLabelHeight = bounds.center.y - transform.position.y;
                chargeLabelOffset = Mathf.Max(bounds.extents.x,bounds.extents.z) + .06f;
            }
            else
            {
                chargeLabelHeight = 1.5f;
                chargeLabelOffset = .7f;
            }
        }

        private void RefreshChargeNumber()
        {
            if (!chargeLabel) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            bool visible = !claimed && !NeedsActivation && view &&
                (player.transform.position-transform.position).sqrMagnitude <= 28f*28f;
            if (chargeLabel.enabled != visible) chargeLabel.enabled = visible;
            if (!visible) return;
            int percent = ChargePercent;
            if (lastDisplayedPercent != percent)
            {
                lastDisplayedPercent = percent;
                chargeLabel.text = PercentStrings[percent];
            }
            Vector3 toward = view.transform.position - transform.position;
            toward.y = 0f;
            chargeLabel.transform.SetPositionAndRotation(transform.position + Vector3.up * chargeLabelHeight +
                toward.normalized * chargeLabelOffset, view.transform.rotation);
        }

        private float ChargeSeconds => Mathf.Max(.1f, settings ? settings.chargeSeconds : chargeSeconds);

        private void DrawGroundCharge(int percent)
        {
            if (!chargeRing || percent == drawnCharge) return;
            drawnCharge = percent;
            chargeProperties.SetFloat("_Progress",Mathf.Clamp01(percent*.01f));
            chargeRing.SetPropertyBlock(chargeProperties);
        }

        private void SetClaimed(bool value)
        {
            if (claimed == value) return;
            claimed = value;
            ChargePercent = value ? 100 : 0;
            DrawGroundCharge(ChargePercent);
            if (chargeRing) chargeRing.enabled = !value;
            if (value)
            {
                if (chargeLabel) chargeLabel.enabled = false;
                if (groundRing) groundRing.enabled = false;
                ShowCharge(false);
            }
            if (groundRing) groundRing.startColor = groundRing.endColor = value ? ClaimedColor : ShrineColor;
            if (!lantern) return;

            lantern.GetPropertyBlock(lanternProperties, emissiveMaterialIndex);
            lanternProperties.SetColor(EmissionColor, value || golden ? new Color(4f, 1.63f, .36f) : Color.black);
            lantern.SetPropertyBlock(lanternProperties, emissiveMaterialIndex);
        }

        private void DrawCharge(float progress)
        {
            if (!chargeTrack) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            if (!view) return;

            Vector3 center = transform.position + Vector3.up * chargeCenterHeight;
            Vector3 towardView = (view.transform.position - center).normalized;
            Vector3 position = center + towardView * (.53f * transform.lossyScale.x);
            Quaternion rotation = view.transform.rotation;
            for (int i = 0; i < RingSegments; i++)
                chargeTrack.SetPosition(i, position + rotation * arc[i]);

            // Offset the fill slightly toward the viewer so it draws above the track.
            Vector3 fillPosition = position + towardView * .015f;

            float steps = progress * RingSegments;
            int fullSteps = Mathf.Min(RingSegments - 1, Mathf.FloorToInt(steps));
            chargeFill.positionCount = fullSteps + 2;
            for (int i = 0; i <= fullSteps; ++i) chargeFill.SetPosition(i, fillPosition + rotation * arc[i]);
            Vector3 tip = Vector3.Lerp(arc[fullSteps], arc[fullSteps + 1], steps - fullSteps);
            chargeFill.SetPosition(fullSteps + 1, fillPosition + rotation * tip);
            ShowCharge(true);
        }

        private void ShowCharge(bool visible)
        {
            if (!chargeTrack) return;
            chargeTrack.enabled = visible;
            chargeFill.enabled = visible;
        }
    }
}
