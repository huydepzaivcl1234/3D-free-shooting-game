using System;

namespace MiningSimulator.Ores
{
    public readonly struct EnemyHandle : IEquatable<EnemyHandle>
    {
        public readonly int index;
        public readonly int generation;
        internal EnemyHandle(int index, int generation) { this.index = index; this.generation = generation; }
        public bool Equals(EnemyHandle other) => index == other.index && generation == other.generation;
        public override bool Equals(object obj) => obj is EnemyHandle other && Equals(other);
        public override int GetHashCode() => unchecked(index * 397 ^ generation);
        public static bool operator ==(EnemyHandle left, EnemyHandle right) => left.Equals(right);
        public static bool operator !=(EnemyHandle left, EnemyHandle right) => !left.Equals(right);
    }
}
