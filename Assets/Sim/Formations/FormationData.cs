using UnityEngine;

namespace AncientWarfare.Sim
{
    // Per-formation mutable state, indexed by formation id. Mirrors the Godot
    // formation data; used by FormationSystem and read by CombatSystem / MoraleSystem.
    public enum Layout { Line, Column, Square, Wedge, Loose, Phalanx, Testudo }

    public sealed class FormationData
    {
        public int Id;
        public Vector3 Anchor, PrevAnchor, Velocity;
        public float Yaw, PrevYaw;
        public Layout Layout;
        public int Files = 10;
        // The width the player (or the setup spec) asked for. FormationSystem may narrow Files
        // temporarily to fit a bridge or gate and restores this value on open ground.
        public int BaseFiles = 10;
        public float Spacing = 1.2f;
        public Vector2[] Offsets;
        public int MemberStart, MemberCount;
        public Vector3 OrderTarget;
        public bool HasOrder;
        public bool FaceTravel;
        public int AttackTargetId = -1;
        // Siege assault target (structure index in StructureStore); -1 for normal orders.
        public int SiegeGateId = -1;
        // Wall / Tower garrison: currently mounted structure index (-1 = on ground) and
        // pending target structure while marching to board.
        public int GarrisonStructureId = -1;
        public int PendingGarrisonId = -1;
        // Equippable battering ram: currently crewed ram id (-1 = none) and pending ram pickup id.
        public int RamId = -1;
        public int PendingRamId = -1;
        public Vector3[] Path = new Vector3[0];
        public int PathIndex;
        public float Speed = 3f;
        public float NavRetryTimer;
        // Seconds the anchor has been unable to advance toward its order. Cleared on progress;
        // a long stall drops a plain move order instead of marching in place forever.
        public float StallTimer;
        public bool HoldFormation;
        public float Cohesion = 1f;
        // Disorder from standing under missile fire (0 = steady, 1 = scattered).
        // Raised on every projectile impact on this formation, decays after a few
        // quiet seconds; scales effective cohesion in CombatSystem.
        public float MissileDisorder;
        public float MissileDisorderAge;
        public Color Color = Color.white;
        public int Team = -1;

        // Per-formation battle record, read by the result screen (kills, damage, MVP) and
        // veterancy (rank grows from experience earned in this battle).
        public int Kills;
        public float DamageDealt;
        public float Experience;
        public int Rank;

        // Rebuild slot offsets from the current layout spec.
        public void RebuildOffsets()
        {
            Offsets = Layout switch
            {
                Layout.Column => FormationLayout.Column(MemberCount, Spacing),
                Layout.Square => FormationLayout.Square(MemberCount, Spacing),
                Layout.Wedge => FormationLayout.Wedge(MemberCount, Spacing),
                Layout.Loose => FormationLayout.Loose(MemberCount, Files, Spacing),
                Layout.Phalanx => FormationLayout.Phalanx(MemberCount, Spacing),
                Layout.Testudo => FormationLayout.Testudo(MemberCount, Spacing),
                _ => FormationLayout.Line(MemberCount, Files, Spacing),
            };
        }

        public Vector3 RenderAnchor(float alpha) => Vector3.Lerp(PrevAnchor, Anchor, alpha);
        public float RenderYaw(float alpha) => PrevYaw + Mathf.DeltaAngle(PrevYaw * Mathf.Rad2Deg, Yaw * Mathf.Rad2Deg) * Mathf.Deg2Rad * alpha;
        public float RenderHeading(float alpha) => RenderYaw(alpha);

        // Right/Forward follow the contract: Right()=(cos yaw,0,-sin yaw),
        // Forward()=(sin yaw,0,cos yaw). Yaw = 0 -> facing +Z.
        public Vector3 Right() => new Vector3(Mathf.Cos(Yaw), 0f, -Mathf.Sin(Yaw));
        public Vector3 Forward() => new Vector3(Mathf.Sin(Yaw), 0f, Mathf.Cos(Yaw));

        public Vector3 WorldSlot(int localSlot)
        {
            if (Offsets == null || localSlot < 0 || localSlot >= Offsets.Length)
                return Anchor;
            var o = Offsets[localSlot];
            return Anchor + Right() * o.x + Forward() * o.y;
        }
    }
}
