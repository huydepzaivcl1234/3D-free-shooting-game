using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    internal sealed class FoePoisonStatus : MonoBehaviour
    {
        private GameObject source;
        private CharacterHealth victim;
        private int ticksLeft;
        private float tickSeconds, nextTick, maxHealthFraction;
        private void Awake() => victim = GetComponent<CharacterHealth>();

        internal void Apply(FoeBossData data, GameObject owner)
        {
            source = owner;
            ticksLeft = Mathf.Max(1, data.poisonTicks);
            tickSeconds = nextTick = Mathf.Max(.1f, data.poisonTickSeconds);
            maxHealthFraction = Mathf.Clamp01(data.poisonMaxHealthFraction);
        }

        internal void ClearSource(GameObject owner)
        {
            if (source == owner) ticksLeft = 0;
        }

        internal void Advance(float dt)
        {
            if (ticksLeft <= 0 || !victim || victim.Health <= 0 || dt <= 0) return;
            nextTick -= dt;
            while (ticksLeft > 0 && nextTick <= .00001f && victim.Health > 0)
            {
                --ticksLeft;
                nextTick += tickSeconds;
                victim.DealPeriodicDamage(victim.MaxHealth * maxHealthFraction, CombatDamageType.Magic, source);
            }
        }

        private void Update()
        {
            if (!RunCheckpoint.IsRestoring) Advance(Time.deltaTime);
        }
    }
}

