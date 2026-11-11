# Interface Contract — shared APIs (workers MUST match these signatures)

These are the C# public APIs the modules expose to each other. Ported from the Godot
source. Workers: implement your module against THESE signatures so the combined project
compiles. Namespace `AncientWarfare.Sim` unless noted. `Vector2/Vector3/Color/Mathf` =
UnityEngine. `Vector2.y` means world Z.

## UnitDefinition  (Data layer, `AncientWarfare.Data`, plain class)
Enums: `WeaponType { Sword, Spear, Axe, Missile, Lance }`,
`ShieldType { None, Light, Heavy }`, `UnitClass { Infantry, Cavalry, Archer }`.
Public fields (defaults): `string UnitName="Soldier"; int UnitSize=20; float Health=100,
Attack=10, Defense=8, Armor=5, Morale=60, Speed=3, Fatigue=100, ChargeStrength=5,
WeaponRange=1.2f, Mass=1, Discipline=1; int Experience=0, MissileAmmo=0;
float ProjectileSpeed=18, FireCooldown=1.5f; bool IsGeneral=false;
WeaponType WeaponType=Sword; ShieldType Shield=Light; UnitClass UnitClass=Infantry;
int Files=10; float Spacing=1.2f;`

## FormationData  (Sim, `Assets/Sim/Formations/FormationData.cs`)
`enum Layout { Line, Column, Square, Wedge, Loose }`
Fields: `int Id; Vector3 Anchor, PrevAnchor, Velocity; float Yaw, PrevYaw;
Layout Layout; int Files=10; float Spacing=1.2f; Vector2[] Offsets;
int MemberStart, MemberCount; Vector3 OrderTarget; bool HasOrder; int AttackTargetId=-1;
Vector3[] Path; int PathIndex; float Speed=3, NavRetryTimer; bool HoldFormation;
float Cohesion=1; Color Color=Color.white; int Team=-1;`
Methods: `void RebuildOffsets(); Vector3 RenderAnchor(float alpha);
float RenderYaw(float alpha); float RenderHeading(float alpha);
Vector3 Right(); Vector3 Forward(); Vector3 WorldSlot(int localSlot);`
`Right()=(cos yaw,0,-sin yaw)`, `Forward()=(sin yaw,0,cos yaw)`.

## FormationSystem  (Sim, `Assets/Sim/Formations/FormationSystem.cs`)
Fields: `List<FormationData> Formations; Vector3[] WorldSlots; SoldierStore Soldiers;
BattleTerrain Terrain; TerrainEffects ServicesEffects; NavQuery NavQuery;`
Const: `CohesionTolerance=2f, ArriveDist=0.25f`.
Methods: `void Setup(SoldierStore store, BattleTerrain ground); void SnapshotPrevious();
bool IsFriendly(int aFid, int bFid); void SyncAnchorToLive(int fid, float dt);
void Tick(float dt);`
`IsFriendly`: same id ⇒ true; both Team>=0 ⇒ Team equal; else non-white Color approx equal.

## BattleTerrain  (Sim, `Assets/Sim/Terrain/BattleTerrain.cs`)
Const `AgentClearance=1.2f`. Fields: `float HalfExtent=30; int GridSize=61;
float MaxPassableSlope=40deg; float[] Heights; byte[] Blocked;` (row-major gz*GridSize+gx).
Methods: `float CellSize(); Vector2 GridToWorldXZ(int gx,int gz);
Vector2 WorldToGrid(Vector2 world); void SetFlat(); void SetHeight(int gx,int gz,float h);
void GenerateHills(int seed,float amplitude=2); float SampleHeight(Vector2 world);
Vector3 SampleNormal(Vector2 world); float SampleSlope(Vector2 world);
bool BlockedAt(Vector2 world); bool IsPassable(Vector2 world,float clearance=0);
void BlockRect(Vector2 min,Vector2 max); void BlockCircle(Vector2 center,float radius);
void ClearBlocked(); Vector2 ClampToBounds(Vector2 world,float margin=0);
Vector2 NearestPassable(Vector2 world,float maxRadius=12,float clearance=0);`

## TerrainEffects  (Sim, `Assets/Sim/Terrain/TerrainEffects.cs`)
`float SpeedMultiplier(Vector2 worldXZ);` (surface speed hook; nullable reference).

## NavQuery  (Sim, `Assets/Sim/Navigation/NavQuery.cs`)
`Vector3[] GetPath(Vector3 from, Vector3 to);` (optional; nullable). Vertical slice may
return a straight line `{ from, to }`; formations still respect terrain passability.

## DamageResolver  (Sim, `Assets/Sim/Combat/DamageResolver.cs`, static)
`int ArcIndex(Vector3 dPos,float dFacing,Vector3 aPos);` (0 front/1 side/2 rear)
`string ArcFor(...); float BlockChance(UnitDefinition d,int arc);
float DamageFor(UnitDefinition a,UnitDefinition d,int arc);
float HitChance(UnitDefinition a,UnitDefinition d,float cohesion);`
Constants: FrontCos=0.5, RearCos=-0.5, HitMin=0.15, HitMax=0.95, ArmorK=20.
(Use int arc internally; string ArcFor only for tests/debug.)

## Sim tick order (BattleSimulation, ported later from battle_simulation.gd)
snapshot_previous (store + formations) → FormationSystem.Tick → Steering.Tick →
CombatSystem.Tick → ProjectileSystem.Tick → MoraleSystem.Tick. Spatial grids rebuilt
BEFORE steering; morale grid rebuilt AFTER steering. 20 Hz fixed dt = 0.05.