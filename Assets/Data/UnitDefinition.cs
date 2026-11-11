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
        public WeaponType WeaponType = WeaponType.Sword;
        public ShieldType Shield = ShieldType.Light;
        public UnitClass UnitClass = UnitClass.Infantry;
        public int Files = 10;
        public float Spacing = 1.2f;
    }
}
