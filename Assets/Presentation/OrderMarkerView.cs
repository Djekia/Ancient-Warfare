using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // LineRenderer ring at the selected formation's order target (move or attack).
    public class OrderMarkerView : MonoBehaviour
    {
        private LineRenderer _lr;
        private readonly Vector3[] _pts = new Vector3[32];
        private bool _ready;

        void Awake()
        {
            _b = Object.FindAnyObjectByType<BattleBootstrap>();
            if (_b == null) return;

            _lr = gameObject.AddComponent<LineRenderer>();
            _lr.useWorldSpace = true;
            _lr.loop = true;
            _lr.positionCount = 32;
            _lr.widthMultiplier = 0.14f;
            _lr.numCornerVertices = 4;
            _lr.numCapVertices = 4;
            _lr.material = new Material(Shader.Find("Sprites/Default"));
            _lr.enabled = false;

            _ready = true;
        }

        void LateUpdate()
        {
            if (_b == null || _b.Sim == null) return;
            int fid = _b.SelectedFormation;
            if (fid < 0) { _lr.enabled = false; return; }

            var forms = _b.Sim.FormationSystem.Formations;
            if (fid >= forms.Count) { _lr.enabled = false; return; }

            FormationData f = forms[fid];
            if (!f.HasOrder) { _lr.enabled = false; return; }

            Vector3 t = f.OrderTarget;
            bool attack = f.AttackTargetId >= 0;

            float r = 1.6f;
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            for (int k = 0; k < 32; k++)
            {
                float a = k / 32f * Mathf.PI * 2f;
                float x = t.x + Mathf.Cos(a) * r;
                float z = t.z + Mathf.Sin(a) * r;
                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                _pts[k] = new Vector3(x, y + 0.14f, z);
            }

            Color c = attack ? new Color(0.9f, 0.35f, 0.3f) : new Color(0.4f, 0.85f, 0.45f);
            _lr.startColor = c;
            _lr.endColor = c;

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