using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // LineRenderer circle around the selected formation.
    public class SelectionRingView : MonoBehaviour
    {
        private LineRenderer _lr;
        private readonly Vector3[] _pts = new Vector3[48];
        private bool _ready;

        void Awake()
        {
            _b = Object.FindAnyObjectByType<BattleBootstrap>();
            if (_b == null) return;

            _lr = gameObject.AddComponent<LineRenderer>();
            _lr.useWorldSpace = true;
            _lr.loop = true;
            _lr.positionCount = 48;
            _lr.widthMultiplier = 0.18f;
            _lr.numCornerVertices = 4;
            _lr.numCapVertices = 4;
            _lr.material = new Material(Shader.Find("Sprites/Default"));
            _lr.startColor = new Color(0.95f, 0.80f, 0.35f, 0.9f); // warm gold
            _lr.endColor = new Color(0.95f, 0.80f, 0.35f, 0.9f);
            _lr.enabled = false;

            _ready = true;
        }

        void LateUpdate()
        {
            if (_b == null || _b.Sim == null) return;
            int fid = _b.SelectedFormation;
            if (fid < 0) { _lr.enabled = false; return; }

            LiveBounds b = _b.Sim.FormationLiveBounds(fid);
            if (b.Alive == 0) { _lr.enabled = false; return; }

            Vector3 center = _b.Sim.FormationCenter(fid);
            float r = Mathf.Max(1.5f, b.Radius + 0.8f);

            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            for (int k = 0; k < 48; k++)
            {
                float a = k / 48f * Mathf.PI * 2f;
                float x = center.x + Mathf.Cos(a) * r;
                float z = center.z + Mathf.Sin(a) * r;
                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                _pts[k] = new Vector3(x, y + 0.12f, z);
            }
            _lr.SetPositions(_pts);
            _lr.enabled = true;
        }

        void OnDestroy()
        {
            if (_lr != null && _lr.material != null) Destroy(_lr.material);
        }

        private BattleBootstrap _b;
    }
}