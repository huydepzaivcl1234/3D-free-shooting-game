using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        internal const int MaxChallengeWaves = 8;
        internal const int MaxChallengeEnemies = MaxChallengeWaves * 6;

        [System.Serializable]
        private struct ChallengeWave
        {
            public bool active;
            public int remaining, pending;
            public Vector3 anchor, rewardPoint;
        }

        private readonly ChallengeWave[] challenges = new ChallengeWave[MaxChallengeWaves];
        private int nextChallengeWave;
        private int bossCurses, remainingPortalBosses, pendingPortalBosses;
        private bool cursedEncounter;
        private float nextShrineSpawnAttempt;
        private float shrineNoticeUntil;
        private ForestShrineKind lastShrineNotice;
        internal bool HasChallengeEnemies
        {
            get
            {
                foreach (var wave in challenges)
                    if (wave.active && wave.remaining > wave.pending) return true;
                return false;
            }
        }
        internal int BossCurses => bossCurses + (cursedEncounter ? Mathf.Max(0, remainingPortalBosses + pendingPortalBosses - 1) : 0);
        internal ForestShrineKind ShrineNotice => lastShrineNotice;
        internal float ShrineNoticeRemaining => Mathf.Max(0f, shrineNoticeUntil - Time.time);

        internal bool CanUseForestShrine(ForestShrineKind kind)
        {
            if (!playerStats || !UsesStageDirector || StageRunComplete || restoringWorld) return false;
            if (kind == ForestShrineKind.Bloody) return spawnSettings.stageBoss && bossCurses < 2;
            if (kind != ForestShrineKind.Challenge) return true;
            if (SkullCutoffReached || DebugSpawningPaused || HordeOnly) return false;
            foreach (var wave in challenges) if (!wave.active) return true;
            return false;
        }

        internal bool TryActivateForestShrine(ForestShrineKind kind, Vector3 point)
        {
            if (!CanUseForestShrine(kind) || (stageLoot && stageLoot.ClaimsInteract)) return false;
            var drops = XPGemManager.For(playerStats);
            switch (kind)
            {
                case ForestShrineKind.Greed:
                    int placed = 0;
                    for (int i = 0; i < 12; i++)
                    {
                        float angle = i * 2.399963f;
                        Vector3 offset = new Vector3(Mathf.Cos(angle), .2f, Mathf.Sin(angle)) * (1f + i * .095f);
                        if (drops.DropPickup(PickupType.Gold, point + offset, 3f)) placed++;
                    }
                    if (placed == 0) return false;
                    AddDifficulty(.05f);
                    break;
                case ForestShrineKind.Challenge:
                    for (int i = 0; i < challenges.Length; i++)
                    {
                        if (challenges[i].active) continue;
                        int size = Random.Range(4, 7);
                        challenges[i] = new ChallengeWave { active = true, remaining = size, pending = size, anchor = point };
                        nextChallengeWave = i;
                        shrineNoticeUntil = 0f;
                        TickForestShrineSpawns(force: true);
                        if (audioManager) audioManager.PlayChallengeShrineSfx(point + Vector3.up);
                        return true;
                    }
                    return false;
                case ForestShrineKind.Bloody:
                    bossCurses++;
                    if (audioManager) audioManager.PlayBossCurseShrineSfx(point + Vector3.up);
                    break;
                case ForestShrineKind.Succ:
                    drops.MagnetizeAllGems();
                    drops.MagnetizeStaminaPotions();
                    break;
                default:
                    return false;
            }
            lastShrineNotice = kind;
            shrineNoticeUntil = Time.time + 2f;
            return true;
        }

        private void TickForestShrineSpawns(bool force = false)
        {
            if (!force && Time.time < nextShrineSpawnAttempt) return;
            nextShrineSpawnAttempt = Time.time + .2f;
            if (pendingPortalBosses > 0 && bossShrinePosition is { } bossPoint)
            {
                if (SpawnCursedPortalBoss(bossPoint))
                {
                    pendingPortalBosses--;
                    remainingPortalBosses++;
                }
            }
            int budget = 3;
            for (int offset = 0; offset < challenges.Length; offset++)
            {
                int id = (nextChallengeWave + offset) % challenges.Length;
                ref var wave = ref challenges[id];
                if (!wave.active) continue;
                if (wave.remaining == 0)
                {
                    TryDropChallengeReward(ref wave);
                    continue;
                }
                if (wave.pending == 0 || budget == 0) continue;
                budget--;
                var entry = RollMonsterEntry();
                if (entry != null && SpawnOne(entry, variant: StageEnemyVariant.Challenge, anchor: wave.anchor, challengeId: id))
                    wave.pending--;
            }
            nextChallengeWave = (nextChallengeWave + 1) % challenges.Length;
        }

        private void BeginPortalEncounter(Vector3 point)
        {
            portalBossActive = true;
            bossShrinePosition = point;
            remainingPortalBosses = 1;
            pendingPortalBosses = bossCurses;
            cursedEncounter = bossCurses > 0;
            bossCurses = 0;
            TickForestShrineSpawns(force: true);
        }

        private void CompleteChallengeEnemy(int id, Vector3 position)
        {
            if ((uint)id >= (uint)challenges.Length) return;
            ref var wave = ref challenges[id];
            if (!wave.active || wave.remaining <= wave.pending) return;
            wave.remaining--;
            // Coalesce kills into one end-of-frame checkpoint with the updated roster.
            if (CoopRoom.Playing) GameSaveHost.RequestCheckpoint();
            if (wave.remaining != 0) return;
            wave.rewardPoint = position + Vector3.up * .5f;
            TryDropChallengeReward(ref wave);
        }

        private void TryDropChallengeReward(ref ChallengeWave wave)
        {
            if (playerStats && XPGemManager.For(playerStats).DropPickup(PickupType.FreeChest, wave.rewardPoint, 1f, shareChest: false))
            {
                wave = default;
                if (CoopRoom.Playing) GameSaveHost.RequestCheckpoint();
            }
        }

        private void RestoreChallenges(SavedWorld saved)
        {
            System.Array.Clear(challenges, 0, challenges.Length);
            if (saved.challenges != null)
            {
                System.Array.Copy(saved.challenges, challenges, Mathf.Min(saved.challenges.Length, challenges.Length));
                return;
            }
            int remaining = Mathf.Clamp(saved.challengeSize - saved.challengeDefeated, 0, 6);
            if (remaining > 0)
                challenges[0] = new ChallengeWave { active = true, remaining = remaining,
                    pending = Mathf.Clamp(saved.challengePending, 0, remaining), anchor = saved.challengeAnchor };
        }

        private void ResetForestShrines()
        {
            System.Array.Clear(challenges, 0, challenges.Length);
            nextChallengeWave = 0;
            bossCurses = remainingPortalBosses = pendingPortalBosses = 0;
            cursedEncounter = portalBossActive = StageExitReady = godPortalEncounter = false;
            bossShrinePosition = null;
            nextShrineSpawnAttempt = shrineNoticeUntil = 0f;
        }

        internal struct ChallengeMarker
        {
            internal EnemyHandle native;
            internal MushroomMonster legacy;
            internal uint lease;
        }

        internal int CopyChallengeMarkers(ChallengeMarker[] output)
        {
            int count = nativeHorde && nativeHorde.Enemies != null
                ? nativeHorde.Enemies.CopyChallengeMarkerTargets(output) : 0;
            foreach (var enemy in alive)
            {
                if (count == output.Length) break;
                if (enemy && enemy.Health && enemy.Health.IsTargetable && enemy.DirectorVariant == StageEnemyVariant.Challenge)
                    output[count++] = new ChallengeMarker { legacy = enemy, lease = enemy.Health.PoolLease };
            }
            return count;
        }

        internal bool TryGetChallengeMarkerPosition(ChallengeMarker marker, out Vector3 point)
        {
            if (marker.native.generation != 0 && nativeHorde && nativeHorde.Enemies != null)
                return nativeHorde.Enemies.TryGetChallengeMarkerPosition(marker.native, out point);
            var enemy = marker.legacy;
            if (enemy && enemy.Health && enemy.Health.PoolLease == marker.lease && enemy.Health.IsTargetable &&
                enemy.DirectorVariant == StageEnemyVariant.Challenge)
            {
                point = enemy.transform.position + Vector3.up * 1.85f;
                return true;
            }
            point = default;
            return false;
        }

        internal float ForestBossRewardMultiplier(StageEnemyVariant variant) =>
            variant == StageEnemyVariant.PortalBoss && cursedEncounter ? 1.5f : 1f;
    }
}
