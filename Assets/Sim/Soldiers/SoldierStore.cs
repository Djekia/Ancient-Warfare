using UnityEngine;

namespace AncientWarfare.Sim
{
    public enum SoldierState { Forming = 0, Moving = 1, Fighting = 2, Routing = 3, Dead = 4 }

    // Data-oriented soldier storage: parallel arrays (SoA), no GameObject per soldier.
    // Tombstone deaths keep indices stable for formation slots and targeting.
    public sealed class SoldierStore
    {
        public int Count;
        public Vector3[] Positions = new Vector3[256];
        public Vector3[] PrevPositions = new Vector3[256];
        public Vector3[] Velocities = new Vector3[256];
        public float[] Facings = new float[256];
        public float[] PrevFacings = new float[256];
        public int[] FormationIds = new int[256];
        public int[] SlotIndices = new int[256];
        public int[] States = new int[256];
        public float[] Hp = new float[256];
        public float[] Morale = new float[256];
        public float[] Fatigue = new float[256];

        private void EnsureCapacity(int need)
        {
            if (need <= Positions.Length) return;
            int cap = Positions.Length;
            while (cap < need) cap *= 2;
            System.Array.Resize(ref Positions, cap);
            System.Array.Resize(ref PrevPositions, cap);
            System.Array.Resize(ref Velocities, cap);
            System.Array.Resize(ref Facings, cap);
            System.Array.Resize(ref PrevFacings, cap);
            System.Array.Resize(ref FormationIds, cap);
            System.Array.Resize(ref SlotIndices, cap);
            System.Array.Resize(ref States, cap);
            System.Array.Resize(ref Hp, cap);
            System.Array.Resize(ref Morale, cap);
            System.Array.Resize(ref Fatigue, cap);
        }

        public int Spawn(int formationId, int slotIndex, Vector3 pos, float maxHp, float baseMorale)
        {
            EnsureCapacity(Count + 1);
            int id = Count;
            Positions[id] = pos;
            PrevPositions[id] = pos;
            Velocities[id] = Vector3.zero;
            Facings[id] = 0f;
            PrevFacings[id] = 0f;
            FormationIds[id] = formationId;
            SlotIndices[id] = slotIndex;
            States[id] = (int)SoldierState.Forming;
            Hp[id] = maxHp;
            Morale[id] = baseMorale;
            Fatigue[id] = 100f;
            Count++;
            return id;
        }

        // Copy current -> previous for render interpolation. Called at tick start.
        public void SnapshotPrevious()
        {
            for (int i = 0; i < Count; i++)
            {
                PrevPositions[i] = Positions[i];
                PrevFacings[i] = Facings[i];
            }
        }

        public void Kill(int i)
        {
            States[i] = (int)SoldierState.Dead;
            Hp[i] = 0f;
            Velocities[i] = Vector3.zero;
        }

        public bool IsAlive(int i) => States[i] != (int)SoldierState.Dead;
    }
}