using AncientWarfare.Data;
using AncientWarfare.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace AncientWarfare.Presentation
{
    // Mirrors the deployment planner's rectangles in world space during setup.
    public sealed class DeploymentBoundaryView : MonoBehaviour
    {
        private const int SamplesPerSide = 24;
        private LineRenderer _playable;
        private LineRenderer _own;
        private LineRenderer _enemy;
        private LineRenderer _objective;
        private BattleBootstrap _battle;
        private Material _material;

        public void Rebuild(BattleBootstrap battle)
        {
            _battle = battle;
            if (_material == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) return;
                _material = new Material(shader);
            }
            var terrain = battle.Sim.Services.Terrain;
            if (terrain == null) return;
            // Red battlefield perimeter: the outer limit of the ground the armies can move and
            // fight over. Sits a few metres inside the mesh edge so the line never clips away.
            if (_playable == null)
            {
                _playable = CreateLine("Playable area border", new Color(0.93f, 0.16f, 0.12f, 0.88f));
                _playable.widthMultiplier = 0.30f;
            }
            float half = BattlefieldCatalog.FieldHalfExtent - 3f;
            TraceSquare(_playable, terrain, half);
            if (_own == null) _own = CreateLine("Player deployment", new Color(1f, 0.77f, 0.36f, 0.91f));
            if (_enemy == null) _enemy = CreateLine("Enemy deployment", new Color(0.95f, 0.44f, 0.37f, 0.58f));
            if (_objective == null)
            {
                _objective = CreateLine("Hold Ground objective", new Color(1f, 0.85f, 0.38f, 0.96f));
                _objective.widthMultiplier = 0.26f;
            }
            var playerColor = new Color(1f, 0.77f, 0.36f, 0.91f);
            var opponentColor = new Color(0.95f, 0.44f, 0.37f, 0.67f);
            _own.startColor = _own.endColor = battle.IsOpponentTeam(0) ? opponentColor : playerColor;
            _enemy.startColor = _enemy.endColor = battle.IsPlayerTeam(1) ? playerColor : opponentColor;

            if (battle.Flow.HasObjective)
            {
                float radius = battle.Flow.ActiveObjectiveRadius;
                for (int i = 0; i < _objective.positionCount; i++)
                {
                    float angle = i * 2f * Mathf.PI / _objective.positionCount;
                    Vector2 p = battle.Flow.Objective + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    _objective.SetPosition(i, new Vector3(p.x, terrain.SampleHeight(p) + 0.18f, p.y));
                }
            }
            var map = battle.MapDef;
            Trace(_own, terrain, map.DeploymentZoneA, map.DeploymentHalfExtent);
            Trace(_enemy, terrain, map.DeploymentZoneB, map.DeploymentHalfExtent);
            LateUpdate();
        }

        private LineRenderer CreateLine(string label, Color color)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = _material;
            line.positionCount = SamplesPerSide * 4;
            line.useWorldSpace = true;
            line.loop = true;
            line.widthMultiplier = 0.16f;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void Trace(LineRenderer line, BattleTerrain terrain, Vector2 center, Vector2 half)
        {
            var corners = new[] { center - half, center + new Vector2(half.x, -half.y),
                center + half, center + new Vector2(-half.x, half.y) };
            for (int side = 0; side < 4; side++)
            for (int sample = 0; sample < SamplesPerSide; sample++)
            {
                Vector2 p = Vector2.Lerp(corners[side], corners[(side + 1) % 4], sample / (float)SamplesPerSide);
                line.SetPosition(side * SamplesPerSide + sample, new Vector3(p.x, terrain.SampleHeight(p) + 0.11f, p.y));
            }
        }

        private static void TraceSquare(LineRenderer line, BattleTerrain terrain, float half)
        {
            var corners = new[]
            {
                new Vector2(-half, -half), new Vector2(half, -half),
                new Vector2(half, half), new Vector2(-half, half)
            };
            for (int side = 0; side < 4; side++)
            for (int sample = 0; sample < SamplesPerSide; sample++)
            {
                Vector2 p = Vector2.Lerp(corners[side], corners[(side + 1) % 4], sample / (float)SamplesPerSide);
                line.SetPosition(side * SamplesPerSide + sample,
                    new Vector3(p.x, terrain.SampleHeight(p) + 0.26f, p.y));
            }
        }

        private void LateUpdate()
        {
            if (_playable == null || _own == null || _enemy == null || _objective == null) return;
            bool inBattle = _battle != null && !_battle.MenuVisible && _battle.Flow != null && !_battle.Flow.IsEnd();
            _playable.enabled = inBattle;
            bool visible = GameSettings.ShowDeploymentOutline && inBattle && _battle.Flow.IsDeploy();
            _own.enabled = _enemy.enabled = visible;
            _objective.enabled = _battle != null && !_battle.MenuVisible && !_battle.Flow.IsEnd()
                && _battle.Flow.HasObjective;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
