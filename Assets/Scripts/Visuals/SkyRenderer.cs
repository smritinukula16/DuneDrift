using UnityEngine;

namespace DuneDrift.Visuals
{
    /// <summary>
    /// Full-screen sky gradient as a tiny vertex-coloured mesh, attached to the camera. Four rows:
    /// top → upper → horizon → below horizon. Only 8 vertex colours change per frame; no allocations.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class SkyRenderer : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [Tooltip("Viewport height of the horizon band (where the sky is brightest).")]
        [SerializeField, Range(0f, 1f)] private float horizonHeight = 0.32f;
        [SerializeField, Range(0f, 1f)] private float upperHeight = 0.62f;
        [SerializeField, Min(1f)] private float overscan = 1.15f;

        private Mesh mesh;
        private readonly Vector3[] vertices = new Vector3[8];
        private readonly Color[] colors = new Color[8];
        private static readonly int[] Triangles = { 0, 2, 1, 1, 2, 3, 2, 4, 3, 3, 4, 5, 4, 6, 5, 5, 6, 7 };
        private float builtSize = -1f, builtAspect = -1f;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = GetComponentInParent<Camera>();
            mesh = new Mesh { name = "Sky" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        private void LateUpdate() => Apply();

        internal void Apply()
        {
            if (targetCamera == null) return;
            if (!Mathf.Approximately(builtSize, targetCamera.orthographicSize) || !Mathf.Approximately(builtAspect, targetCamera.aspect))
                RebuildGeometry();

            AtmosphereController atmo = AtmosphereController.Active;
            if (atmo == null) return;
            ref readonly AtmospherePalette p = ref atmo.Current;
            Color top = VisualUtil.ToVertex(p.skyTop), upper = VisualUtil.ToVertex(p.skyUpper), horizon = VisualUtil.ToVertex(p.skyHorizon);
            colors[0] = colors[1] = top;
            colors[2] = colors[3] = upper;
            colors[4] = colors[5] = horizon;
            colors[6] = colors[7] = horizon;
            mesh.SetColors(colors);
        }

        private void RebuildGeometry()
        {
            builtSize = targetCamera.orthographicSize;
            builtAspect = targetCamera.aspect;
            Vector2 half = VisualUtil.HalfExtents(targetCamera) * overscan;
            float Y(float viewport) => (viewport - 0.5f) * 2f * targetCamera.orthographicSize;
            float[] rows = { half.y, Y(upperHeight), Y(horizonHeight), -half.y };
            for (int r = 0; r < 4; r++)
            {
                vertices[r * 2] = new Vector3(-half.x, rows[r], 0f);
                vertices[r * 2 + 1] = new Vector3(half.x, rows[r], 0f);
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = Triangles;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(half.x * 2f, half.y * 2f, 1f));
        }
    }
}
