namespace AncientWarfare.Data
{
    public enum WeaponType { Sword, Spear, Axe, Missile, Lance }
    public enum ShieldType { None, Light, Heavy }
    public enum UnitClass { Infantry, Cavalry, Archer }

    // Plain data class mirroring unit_definition.gd. Balances must match the Godot source.
    public class UnitDefinition
    {
        public string UnitName = "Soldier";
        public int UnitSize = 20;
        public float Health = 100f;
        public float Attack = 10f;
        public float Defense = 8f;
        public float Armor = 5f;
        public float Morale = 60f;
        public float Speed = 3f;
        public float Fatigue = 100f;
        public float ChargeStrength = 5f;
        public float WeaponRange = 1.2f;
        public float Mass = 1f;
        public float Discipline = 1f;
        public int Experience = 0;
        public int MissileAmmo = 0;
        public float ProjectileSpeed = 18f;
        public float FireCooldown = 1.5f;
        public bool IsGeneral = false;
        // v1.9: a missile formation with this flag performs one automatic fall-back after its
        // last arrow is thrown instead of standing in place or charging into melee.
        public bool SkirmishWithdraw = false;
        // v1.9: heavy shot / shock troops project a morale disturbance around the point of
        // impact (missiles) or the struck soldier (charges). Zero disables the mechanic.
        public float ShockRadius = 0f;
        public float ShockStrength = 0f;
        public WeaponType WeaponType = WeaponType.Sword;
        public ShieldType Shield = ShieldType.Light;
        public UnitClass UnitClass = UnitClass.Infantry;
        public int Files = 10;
        public float Spacing = 1.2f;
    }
}
