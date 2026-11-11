using UnityEngine;

namespace AncientWarfare.Sim
{
    // Per-formation mutable state, indexed by formation id. Mirrors the Godot
    // formation data; used by FormationSystem and read by CombatSystem / MoraleSystem.
    public enum Layout { Line, Column, Square, Wedge, Loose }

    public sealed class FormationData
    {
        public int Id;
        public Vector3 Anchor, PrevAnchor, Velocity;
        public float Yaw, PrevYaw;
        public Layout Layout;
        public int Files = 10;
        public float Spacing = 1.2f;
        public Vector2[] Offsets;
        public int MemberStart, MemberCount;
        public Vector3 OrderTarget;
        public bool HasOrder;
        public int AttackTargetId = -1;
        public Vector3[] Path = new Vector3[0];
        public int PathIndex;
        public float Speed = 3f;
        public float NavRetryTimer;
        public bool HoldFormation;
        public float Cohesion = 1f;
        public Color Color = Color.white;
        public int Team = -1;

        // Rebuild slot offsets from the current layout spec.
        public void RebuildOffsets()
        {
            Offsets = Layout switch
            {
                Layout.Column => FormationLayout.Column(MemberCount, Spacing),
                Layout.Square => FormationLayout.Square(MemberCount, Spacing),
                Layout.Wedge => FormationLayout.Wedge(MemberCount, Spacing),
                Layout.Loose => FormationLayout.Loose(MemberCount, Files, Spacing),
                _ => FormationLayout.Line(MemberCount, Files, Spacing),
            };
        }

        public Vector3 RenderAnchor(float alpha) => Vector3.Lerp(PrevAnchor, Anchor, alpha);
        public float RenderYaw(float alpha) => Mathf.Lerp(PrevYaw, Yaw, alpha);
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
