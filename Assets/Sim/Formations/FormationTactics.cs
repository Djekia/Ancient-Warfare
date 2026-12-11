using AncientWarfare.Data;
using UnityEngine;

namespace AncientWarfare.Sim
{
    // Pure formation-level combat modifiers. Layout is an ORDER, not a cosmetic slot pattern:
    // each drill trades reach, protection, missile exposure and mobility. Every value here is a
    // multiplier around 1.0f and is applied after the deterministic RNG rolls so changing a
    // layout never reorders an existing swing/projectile stream.
    public static class FormationTactics
    {
        public const float MinBlockChance = 0f;
        public const float MaxBlockChance = 0.95f;

        // Attacker / defender accuracy. Loose order skirmishes better but exposes more targets;
        // close orders trade a little reach for protection.
        public static float MeleeHitMult(Layout attacker, Layout defender, int arc)
        {
            float a = attacker switch
            {
                Layout.Wedge => 1.10f,
                Layout.Loose => 1.08f,
                Layout.Phalanx => 1.02f,
                Layout.Testudo => 0.90f,
                Layout.Square => 0.96f,
                _ => 1f,
            };
            float d = defender switch
            {
                Layout.Square => 0.92f,
                Layout.Phalanx => arc == 0 ? 0.92f : 1.04f,
                Layout.Testudo => 0.88f,
                Layout.Loose => 1.10f,
                Layout.Wedge => 1.02f,
                _ => 1f,
            };
            return a * d;
        }

        // Landing damage. Spear phalanx is dangerous from the front but brittle on the flank;
        // wedges concentrate shock; testudo and square sacrifice output for survival.
        public static float MeleeDamageMult(Layout attacker, Layout defender, WeaponType weapon, int arc)
        {
            float a = attacker switch
            {
                Layout.Wedge => 1.18f,
                Layout.Phalanx => weapon == WeaponType.Spear ? 1.18f : 1.05f,
                Layout.Loose => 1.05f,
                Layout.Testudo => 0.92f,
                Layout.Square => 0.96f,
                _ => 1f,
            };
            float d = defender switch
            {
                Layout.Phalanx => arc == 0 ? 0.82f : 1.06f,
                Layout.Square => arc == 0 ? 0.88f : 0.94f,
                Layout.Testudo => 0.86f,
                Layout.Loose => 1.18f,
                Layout.Wedge => 1.05f,
                _ => 1f,
            };
            return a * d;
        }

        public static float BlockChanceMult(Layout defender, int arc)
        {
            return defender switch
            {
                Layout.Testudo => arc == 0 ? 1.8f : 1.3f,
                Layout.Square => 1.15f,
                Layout.Phalanx => arc == 0 ? 1.25f : 1f,
                Layout.Loose => 0.6f,
                _ => 1f,
            };
        }

        // Missiles interact with the SHAPE of the target, not the attacker: a locked shield roof
        // turns arrows into glancing blows, while dispersed skirmishers present far fewer bodies
        // to aim at. Loose pays for that scatter with melee fragility (see the Melee* curves);
        // the old 1.15 hit/damage multipliers contradicted the drill's own description.
        public static float MissileHitMult(Layout defender)
        {
            return defender switch
            {
                Layout.Testudo => 0.45f,
                Layout.Square => 0.90f,
                Layout.Phalanx => 1.05f,
                Layout.Loose => 0.70f,
                _ => 1f,
            };
        }

        public static float MissileDamageMult(Layout defender)
        {
            return defender switch
            {
                Layout.Testudo => 0.35f,
                Layout.Square => 0.90f,
                Layout.Phalanx => 1.08f,
                Layout.Loose => 1f,
                _ => 1f,
            };
        }

        // Anti-cavalry drills. Square is the classic answer to a charge; phalanx holds if the
        // horsemen hit the front but is far worse if they arrive from the side or rear.
        public static float ChargeDamageTakenMult(Layout defender, int arc)
        {
            return defender switch
            {
                Layout.Square => 0.45f,
                Layout.Phalanx => arc == 0 ? 0.65f : 1.10f,
                Layout.Testudo => 0.80f,
                Layout.Loose => 1.20f,
                Layout.Wedge => 1.05f,
                _ => 1f,
            };
        }

        public static float ChargeShockMult(Layout defender)
        {
            return defender switch
            {
                Layout.Square => 0.35f,
                Layout.Phalanx => 0.60f,
                Layout.Testudo => 0.70f,
                Layout.Loose => 1.25f,
                _ => 1f,
            };
        }

        // Formation anchor and slot speed. Close-order drills are slow but steady; columns and
        // wedges move faster, which makes flanking marches a real tactical choice.
        public static float MoveSpeedMult(Layout layout)
        {
            return layout switch
            {
                Layout.Column => 1.12f,
                Layout.Wedge => 1.08f,
                Layout.Loose => 1.06f,
                Layout.Phalanx => 0.82f,
                Layout.Testudo => 0.72f,
                Layout.Square => 0.88f,
                _ => 1f,
            };
        }

        // Crowding pressure and flank panic. A disciplined close order resists the psychological
        // effect of being surrounded; loose troops feel it sharply.
        public static float MoralePressureMult(Layout layout)
        {
            return layout switch
            {
                Layout.Square => 0.70f,
                Layout.Phalanx => 0.80f,
                Layout.Testudo => 0.65f,
                Layout.Wedge => 0.90f,
                Layout.Loose => 1.20f,
                _ => 1f,
            };
        }

        public static string DrillDescription(Layout layout)
        {
            return layout switch
            {
                Layout.Phalanx => "Frontal spear wall; strong head-on, vulnerable on the flank.",
                Layout.Testudo => "Shield roof; excellent missile cover, slow and weak in melee.",
                Layout.Square => "All-round anti-cavalry hedgehog; steady under charge and panic.",
                Layout.Wedge => "Fast shock formation; concentrates a breakthrough at the tip.",
                Layout.Loose => "Open skirmish order; hard to hit with missiles, fragile in melee.",
                Layout.Column => "Narrow and fast; ideal for corridors and flanking routes.",
                _ => "Balanced line; no special strengths or weaknesses.",
            };
        }

        // The actual multipliers behind a drill, not prose. Measured against a line-ordered
        // swordsman attacking the front arc, so the numbers are exactly what combat applies
        // in the common case. Two lines: melee first, then missile/movement.
        public static string DrillModifierLines(Layout layout)
        {
            var melee = new System.Text.StringBuilder();
            Append(melee, "melee hit", MeleeHitMult(layout, Layout.Line, 0));
            Append(melee, "melee dmg", MeleeDamageMult(layout, Layout.Line, WeaponType.Sword, 0));
            Append(melee, "block", BlockChanceMult(layout, 0));
            Append(melee, "charge taken", ChargeDamageTakenMult(layout, 0));
            Append(melee, "panic", MoralePressureMult(layout));

            var other = new System.Text.StringBuilder();
            Append(other, "missile hit", MissileHitMult(layout));
            Append(other, "missile dmg", MissileDamageMult(layout));
            Append(other, "speed", MoveSpeedMult(layout));

            string first = melee.Length > 0 ? melee.ToString() : "no melee modifiers";
            return other.Length > 0 ? first + "\n" + other : first;
        }

        private static void Append(System.Text.StringBuilder sb, string label, float mult)
        {
            if (Mathf.Abs(mult - 1f) < 0.005f) return;
            if (sb.Length > 0) sb.Append("  ·  ");
            sb.Append(label).Append(" \u00d7").Append(mult.ToString("0.00"));
        }
    }
}
