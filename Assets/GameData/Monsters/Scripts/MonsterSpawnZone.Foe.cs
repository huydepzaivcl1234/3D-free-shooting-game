using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        internal const int FoeSaveKind = 5;
        private const int FoeSummonTag = -113;
        [SerializeField] private FoeBossData foeBossData;
        private static FoeBossData defaultFoeBossData;
        private readonly List<GodBossController> portalGodBosses = new(3);
        private readonly List<FoeBossController> shrineFoes = new(4);
        private bool godPortalEncounter;
        private readonly Vector3[] foeSummonPoints = new Vector3[3];

        internal int PortalGodCount => portalGodBosses.Count;

        private FoeBossData FoeData => foeBossData ? foeBossData :
            defaultFoeBossData ? defaultFoeBossData :
            (defaultFoeBossData = Resources.Load<FoeBossData>("FoeBoss/Foe Boss Settings"));

        private bool HasFoeShrines => FoeData && FoeData.prefab;
        private bool HasGodPortals => UsesStageDirector && godBossData && godBossData.prefab;
        private bool HasActiveShrineBoss => !HasFoeShrines && godBoss != null;

        private bool TrySummonFoe(GodShrineState shrine)
        {
            if (!HasFoeShrines || !GodShrineWindowOpen || shrine == null || shrine.used || SkullCutoffReached)
                return false;
            if (!TryPlaceEncounterBoss(FoeData.prefab.GetComponent<CharacterController>(), shrine.point, 4f, 13f,
                    out var point, out var rotation)) return false;
            var foe = RentEnemy(FoeData.prefab, point, rotation);
            if (!foe) return false;
            if (!TryReserveBossSlot())
            {
                legacyPool.Return(foe.gameObject);
                return false;
            }
            shrineFoes.Add(foe);
            foe.Initialize(this, player, FoeBossData.CompletedMinutes(spawnElapsedSeconds));
            GameData.Player.Script.SurvivorMonsterDiscovery.Announce(foe, FoeData.prefab, "Foe Creature", true);
            foe.Defeated += OnFoeDefeated;
            shrine.used = true;
            if (shrine.instance) shrine.instance.SetActive(false);
            CaptureWorldsIfDue(force: true);
            GameSave.Save();
            ForecastChanged?.Invoke();
            return true;
        }

        private void OnFoeDefeated(FoeBossController foe)
        {
            foe.Defeated -= OnFoeDefeated;
            shrineFoes.Remove(foe);
            var p = foe.transform.position;
            var loot = foe.Data.rewards;
            if (loot)
            {
                MonsterKillCredit.Notify(foe.Health.LastDamageSource, loot, true, MonsterLootSettings.RewardsFor(loot).experience);
                GrantRewards(loot, p, 1f, 1f, 1, ResolveSupportKillPlayer(foe.Health.LastDamageSource));
            }
            if (playerStats) XPGemManager.For(playerStats).DropPickup(PickupType.FreeChest, p + Vector3.up * .5f, 1f, shareChest: false);
            NotifyDefeated(p);
            ForecastChanged?.Invoke();
            GameSaveHost.RequestCheckpoint();
        }

        internal void ForgetFoe(FoeBossController boss)
        {
            boss.Defeated -= OnFoeDefeated;
            shrineFoes.Remove(boss);
        }

        private bool TryReserveBossSlot()
        {
            int living = LivingCountOnField();
            return living < LivingMonsterLimit || (living == LivingMonsterLimit && nativeHorde &&
                nativeHorde.Enemies != null && nativeHorde.Enemies.TryRecycleForGodShrine(player.transform.position));
        }

        private bool TryPlaceEncounterBoss(CharacterController body, Vector3 anchor, float low, float high,
            out Vector3 point, out Quaternion facing)
        {
            point = default;
            facing = Quaternion.identity;
            if (!body || !player) return false;
            for (int attempt = 0; attempt < 28; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(low, attempt < 12 ? low + (high - low) * .6f : high);
                var candidate = anchor + new Vector3(offset.x, 0, offset.y);
                if (!TryFindGround(candidate, out var ground) || !FitsEncounterActor(ground.point, body.radius, body.height))
                    continue;
                var direction = Vector3.ProjectOnPlane(player.transform.position - ground.point, Vector3.up);
                point = ground.point + Vector3.up * .045f;
                facing = direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : Quaternion.identity;
                return true;
            }
            return false;
        }

        private bool FitsEncounterActor(Vector3 point, float radius, float height)
        {
            Vector3 delta = player.transform.position - point;
            delta.y = 0;
            if (delta.sqrMagnitude < Mathf.Pow(Mathf.Max(3f, radius + 1.3f), 2)) return false;
            var grid = WorldNavigationGrid.Instance;
            if (grid && !grid.IsSpawnPlacementClear(point, radius, height)) return false;
            return !Physics.CheckCapsule(point + Vector3.up * (radius + .12f),
                point + Vector3.up * Mathf.Max(radius + .12f, height - radius), radius * .96f,
                SpawnBlockers, QueryTriggerInteraction.Ignore);
        }

        private bool TrySpawnPortalGod(Vector3 anchor)
        {
            if (!HasGodPortals || SkullCutoffReached || HordeOnly ||
                !TryPlaceEncounterBoss(godBossData.prefab.GetComponent<CharacterController>(), anchor, 7f, 23f,
                    out var point, out var rotation)) return false;
            var boss = RentEnemy(godBossData.prefab, point, rotation);
            if (!boss) return false;
            if (!TryReserveBossSlot())
            {
                legacyPool.Return(boss.gameObject);
                return false;
            }
            int appearance = Mathf.Max(1, GameSave.GetInt(GodAppearanceKey) + 1);
            boss.Initialize(this, player, SpawnDayNumber, appearance, godBossData.ShrineMultiplier(spawnElapsedSeconds));
            BindPortalGod(boss);
            GameSave.SetInt(GodAppearanceKey, appearance);
            GameData.Player.Script.SurvivorMonsterDiscovery.Announce(boss, godBossData.prefab,
                MiningLocalization.TextKey("SURVIVOR_GOD_BOSS_LABEL", "God Boss"), true);
            ForecastChanged?.Invoke();
            return true;
        }

        private void BindPortalGod(GodBossController boss)
        {
            portalGodBosses.Add(boss);
            boss.Defeated += OnPortalGodDefeated;
        }

        private void OnPortalGodDefeated(GodBossController boss)
        {
            boss.Defeated -= OnPortalGodDefeated;
            portalGodBosses.Remove(boss);
            OnGodDefeated(boss);
            OnDirectorEnemyDefeated(StageEnemyVariant.PortalBoss, boss.transform.position);
            GameSaveHost.RequestCheckpoint();
        }

        private bool SpawnCursedPortalBoss(Vector3 point)
        {
            if (godPortalEncounter) return TrySpawnPortalGod(point);
            // Continue pre-update runs with the same boss type already recorded in their checkpoint.
            var entry = DirectorEntry(spawnSettings.stageBoss);
            return SpawnOne(entry, variant: StageEnemyVariant.PortalBoss, anchor: point) ||
                SpawnOne(entry, variant: StageEnemyVariant.PortalBoss);
        }

        internal bool CanAttemptFoeSummon(FoeBossController foe)
        {
            if (!foe || !shrineFoes.Contains(foe) || DebugSpawningPaused || SkullCutoffReached || Time.time < foe.NextMinionCheck)
                return false;
            foe.NextMinionCheck = Time.time + .4f;
            return PrepareNativeHorde() && nativeHorde.Enemies.CountSummonsWithTag(FoeSummonTag) + 3 <=
                Mathf.Max(3, foe.Data.maxLivingFoeSummons);
        }

        internal int SummonFoeMinions(FoeBossController foe)
        {
            if (!foe || !shrineFoes.Contains(foe) || DebugSpawningPaused || SkullCutoffReached || !PrepareNativeHorde()) return 0;
            if (nativeHorde.Enemies.CountSummonsWithTag(FoeSummonTag) + 3 > Mathf.Max(3, foe.Data.maxLivingFoeSummons)) return 0;
            var entry = RollMonsterEntry();
            var species = entry == null ? null : NativeSpeciesFor(entry.prefab);
            if (!species)
            {
                foreach (var common in RegularEntries)
                {
                    if (common?.prefab == null) continue;
                    species = NativeSpeciesFor(common.prefab);
                    if (species) { entry = common; break; }
                }
            }
            if (!species || !entry.prefab.TryGetComponent<CharacterController>(out var body)) return 0;

            int elite = foe.Data.RollsElite(foe.Health.Health / foe.Health.MaxHealth, Random.value)
                ? Random.Range(0, 3) : -1;
            float angle = Random.Range(0, 360f);
            for (int i = 0; i < foeSummonPoints.Length; ++i)
            {
                float scale = i == elite ? EliteSize : 1f;
                float radius = entry.prefab.EnvironmentRadius(body) * scale;
                float height = entry.prefab.EnvironmentHeight(body) * scale;
                bool found = false;
                for (int j = 0; j < 22; ++j)
                {
                    Vector3 offset = Quaternion.Euler(0, angle + i * 120f + j * 35f, 0) *
                        Vector3.forward * Mathf.Lerp(3.6f, 8.5f, j / 21f);
                    if (!TryFindGround(foe.transform.position + offset, out var ground) ||
                        nativeHorde.Enemies.WouldShiftSpawn(ground.point) || !FitsEncounterActor(ground.point, radius, height)) continue;
                    bool spaced = true;
                    for (int k = 0; k < i; ++k)
                        if ((foeSummonPoints[k] - ground.point).sqrMagnitude < 5f) spaced = false;
                    if (!spaced) continue;
                    foeSummonPoints[i] = ground.point + Vector3.up * .05f;
                    found = true;
                    break;
                }
                if (!found) return 0;
            }

            int spawned = 0;
            for (int i = 0; i < foeSummonPoints.Length; ++i)
            {
                if (!TryReserveBossSlot()) break;
                if (SpawnNativeRegular(entry, species, foeSummonPoints[i],
                    i == elite ? StageEnemyVariant.Elite : StageEnemyVariant.Normal,
                    overtime: false, summon: true, challengeId: FoeSummonTag)) ++spawned;
            }
            return spawned;
        }

        private void CaptureFoeEncounter(SavedWorld save)
        {
            save.godPortalEncounter = godPortalEncounter;
            foreach (var foe in shrineFoes)
            {
                if (!foe || !foe.Health || foe.Health.Health <= 0) continue;
                var record = new SavedMonster { kind = FoeSaveKind, appearance = foe.MinutesAtSummon };
                record.CaptureHealth(foe.Health);
                save.monsters.Add(record);
            }
        }

        private bool RestoreFoeEncounter(SavedMonster record, SavedWorld save, WorldNavigationGrid navigation)
        {
            if (!HasFoeShrines) return false;
            ResolvePortalRecord(record, save.runtime, navigation, FoeData.prefab.GetComponent<CharacterController>());
            var foe = RentEnemy(FoeData.prefab, record.position, record.rotation, loading: true);
            if (!foe) return false;
            shrineFoes.Add(foe);
            foe.Initialize(this, player, Mathf.Max(0, record.appearance));
            record.RestoreHealth(foe.Health);
            foe.Defeated += OnFoeDefeated;
            return true;
        }

        private void ResetFoeAndPortalEncounters()
        {
            while (shrineFoes.Count > 0)
            {
                var boss = shrineFoes[^1];
                shrineFoes.RemoveAt(shrineFoes.Count - 1);
                if (!boss) continue;
                boss.Defeated -= OnFoeDefeated;
                if (player && player.TryGetComponent<FoePoisonStatus>(out var poison)) poison.ClearSource(boss.gameObject);
                legacyPool.Return(boss.gameObject);
            }
            for (int i = portalGodBosses.Count - 1; i >= 0; i--)
            {
                var boss = portalGodBosses[i];
                portalGodBosses.RemoveAt(i);
                if (!boss) continue;
                boss.Defeated -= OnPortalGodDefeated;
                legacyPool.Return(boss.gameObject);
            }
            godPortalEncounter = false;
        }
    }
}
