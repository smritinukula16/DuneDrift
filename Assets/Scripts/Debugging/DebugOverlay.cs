using System.Collections.Generic;
using System.Text;
using DuneDrift.Core;
using DuneDrift.Player;
using DuneDrift.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DuneDrift.Debugging
{
    /// <summary>
    /// Runtime debug tools, visible in the Game view and in builds.
    ///   F1: state panel (game state, speed, grounded/probe, slope and board angles, flip and landing data).
    ///   F2: world overlay. Terrain colliders (green), ground probe (yellow = grounded, grey = airborne),
    ///       ground normal (cyan), velocity (white), board direction (magenta = flipping), slope tangent (orange).
    /// Lines are thin quads in a dynamic mesh rendered by a normal MeshRenderer (drawn on top via sorting order),
    /// so they show up through the regular URP 2D pipeline in the Game view, builds and captures. (Line-topology
    /// meshes and GL calls do not render reliably in the URP 2D Renderer.)
    /// </summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        [SerializeField] private GameManager gameManager;
        [SerializeField] private PlayerController player;
        [SerializeField] private TerrainGenerator terrain;
        [SerializeField] private ScoreSystem score;
        [Tooltip("Vertex-colour unlit material for the line mesh (Debug_Lines). Must not be shared with SpriteRenderers.")]
        [SerializeField] private Material lineMaterial;

        [Header("Toggles")]
        [SerializeField] private bool showPanel = false;
        [SerializeField] private bool showGroundDetection = false;
        [SerializeField] private bool showTerrainColliders = false;

        [Tooltip("Sorting order of the line mesh (above gameplay sprites).")]
        [SerializeField] private int sortingOrder = 1000;
        [Tooltip("Line thickness in world units.")]
        [SerializeField, Min(0.005f)] private float lineWidth = 0.05f;

        private readonly StringBuilder sb = new StringBuilder(512);
        private readonly List<Vector3> lineVerts = new List<Vector3>(4096);
        private readonly List<Color> lineColors = new List<Color>(4096);
        private readonly List<int> lineIndices = new List<int>(4096);
        private Mesh lineMesh;
        private MeshRenderer lineRenderer;
        private Color currentColor = Color.white;
        private GUIStyle style;
        private float smoothedFps = 60f;

        public bool ShowPanel { get => showPanel; set => showPanel = value; }
        public bool ShowWorldOverlay
        {
            get => showGroundDetection || showTerrainColliders;
            set { showGroundDetection = value; showTerrainColliders = value; }
        }

        private void Awake()
        {
            if (gameManager == null) gameManager = GetComponent<GameManager>();
            if (gameManager != null)
            {
                if (player == null) player = gameManager.Player;
                if (terrain == null) terrain = gameManager.Terrain;
                if (score == null) score = gameManager.Score;
            }
        }

        private void Start()
        {
            // A world-space child at the origin holds the line mesh.
            var go = new GameObject("DebugLines");
            go.transform.SetParent(null, false);
            lineMesh = new Mesh { name = "DebugLines", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            lineMesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = lineMesh;
            lineRenderer = go.AddComponent<MeshRenderer>();
            lineRenderer.sharedMaterial = lineMaterial;
            lineRenderer.sortingLayerName = "Foreground";   // above every gameplay and background layer
            lineRenderer.sortingOrder = sortingOrder;
            lineRenderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (lineRenderer != null) Destroy(lineRenderer.gameObject);
            if (lineMesh != null) Destroy(lineMesh);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f1Key.wasPressedThisFrame) showPanel = !showPanel;
                if (kb.f2Key.wasPressedThisFrame) ShowWorldOverlay = !ShowWorldOverlay;
            }
            if (Time.unscaledDeltaTime > 0f) smoothedFps = Mathf.Lerp(smoothedFps, 1f / Time.unscaledDeltaTime, 0.05f);
        }

        // ------------------------------------------------------------------ panel

        private void OnGUI()
        {
            if (!showPanel || player == null) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(11, Screen.height / 50), richText = true };
                style.normal.textColor = Color.white;
            }

            sb.Clear();
            sb.Append("<b>DEBUG</b>  (F1 panel, F2 world overlay)\n");
            if (gameManager != null) sb.Append("State: ").Append(gameManager.State).Append('\n');
            sb.AppendFormat("Speed: {0:0.0} u/s  (target {1:0.0})  vel ({2:0.0}, {3:0.0})\n", player.Speed, player.TargetSpeed, player.Velocity.x, player.Velocity.y);
            GroundInfo g = player.LastGroundProbe;
            sb.AppendFormat("Grounded: {0}  probe dist {1:0.00}  normal ({2:0.00}, {3:0.00})\n", player.IsGrounded ? "YES" : "no", g.HasGroundBelow ? g.Distance : -1f, g.Normal.x, g.Normal.y);
            sb.AppendFormat("Slope: {0:0.0}°  Board: {1:0.0}°  Δ {2:0.0}°\n", player.SlopeAngle, player.BoardAngle, Mathf.DeltaAngle(player.BoardAngle, player.SlopeAngle));
            sb.AppendFormat("Ang. vel: {0:0}°/s  Flipping: {1}  Air rot: {2:0}°  Flips: {3}\n", player.BoardAngularVelocity, player.IsFlipping ? "YES" : "no", player.AirRotation, player.CurrentFlips);
            sb.AppendFormat("Air time: {0:0.00}s  Jumps: {1}  Crashed: {2}\n", player.AirTime, player.JumpCount, player.IsCrashed);
            if (player.HasLanded) sb.Append("Last landing: ").Append(player.LastLanding.ToString()).Append('\n');
            if (!player.IsGrounded && player.IsRunning && !player.IsCrashed) sb.Append("Landing now would be: ").Append(PredictLanding()).Append('\n');
            if (score != null) sb.AppendFormat("Score {0}  (dist {1} + tricks {2})  x{3}  combo {4:0.0}s\n", score.Score, score.DistancePoints, score.TrickPoints, score.Multiplier, score.ComboTimeRemaining);
            if (terrain != null && terrain.Profile != null) sb.AppendFormat("Terrain: {0}  chunks {1}\n", terrain.Profile.Describe(), terrain.ActiveChunkCount);
            sb.AppendFormat("FPS: {0:0}", smoothedFps);

            float w = Screen.width * 0.42f;
            GUI.Box(new Rect(Screen.width - w - 10f, Screen.height * 0.15f, w, style.lineHeight * 13f), sb.ToString(), style);
        }

        private string PredictLanding()
        {
            if (terrain == null) return "?";
            float x = player.transform.position.x;
            float slopeBelow = Mathf.Atan(terrain.Profile.GetSlope(x)) * Mathf.Rad2Deg;
            LandingInfo info = LandingEvaluator.Evaluate(player.BoardAngle, player.BoardAngularVelocity, slopeBelow,
                                                         player.AirRotation, player.AirTime, player.LandingSettings);
            return info.Quality.ToString();
        }

        // ------------------------------------------------------------------ world lines

        private void LateUpdate()
        {
            if (lineRenderer == null) return;
            bool show = ShowWorldOverlay && lineMaterial != null;
            lineRenderer.enabled = show;
            if (!show) return;

            lineVerts.Clear(); lineColors.Clear(); lineIndices.Clear();
            if (showTerrainColliders && terrain != null) DrawTerrainColliders();
            if (showGroundDetection && player != null) DrawPlayer();

            lineMesh.Clear();
            lineMesh.SetVertices(lineVerts);
            lineMesh.SetColors(lineColors);
            lineMesh.SetTriangles(lineIndices, 0);
            lineMesh.RecalculateBounds();
        }

        private void DrawTerrainColliders()
        {
            SetColor(Color.green);
            foreach (TerrainChunk chunk in terrain.ActiveChunks)
            {
                EdgeCollider2D edge = chunk.Edge;
                if (edge == null) continue;
                Vector2[] pts = edge.points;
                Transform t = chunk.transform;
                for (int i = 1; i < pts.Length; i++)
                {
                    Line(t.TransformPoint(pts[i - 1]), t.TransformPoint(pts[i]));
                }
                // Chunk boundary tick
                Vector3 start = t.TransformPoint(pts[0]);
                Line(start + Vector3.down * 0.5f, start + Vector3.up * 0.5f);
            }
        }

        private void DrawPlayer()
        {
            Vector3 p = player.transform.position;
            var circle = player.GetComponent<CircleCollider2D>();
            float r = circle != null ? circle.radius * player.transform.lossyScale.y : 0.3f;

            SetColor(player.IsGrounded ? Color.yellow : new Color(0.6f, 0.6f, 0.6f));
            Circle(p, r);
            GroundInfo g = player.LastGroundProbe;
            if (g.HasGroundBelow)
            {
                Line(p, g.Point);
                SetColor(Color.cyan);
                Line(g.Point, g.Point + g.Normal * 1.2f);
                SetColor(new Color(1f, 0.55f, 0f));
                Vector2 tangent = new Vector2(g.Normal.y, -g.Normal.x);
                Line(g.Point - tangent * 1.2f, g.Point + tangent * 1.2f);
            }

            SetColor(Color.white);
            Line(p, p + (Vector3)(player.Velocity * 0.15f));

            SetColor(player.IsFlipping ? Color.magenta : new Color(1f, 0.4f, 0.8f));
            float a = player.BoardAngle * Mathf.Deg2Rad;
            Line(p, p + new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * 1.4f);
        }

        private void SetColor(Color c) =>
            currentColor = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        private void Line(Vector3 a, Vector3 b)
        {
            a.z = b.z = 0f;   // same plane as the terrain; sorting order puts the lines on top
            Vector3 dir = b - a;
            if (dir.sqrMagnitude < 1e-8f) return;
            Vector3 side = new Vector3(-dir.y, dir.x, 0f).normalized * (lineWidth * 0.5f);
            int i = lineVerts.Count;
            lineVerts.Add(a - side); lineVerts.Add(a + side); lineVerts.Add(b + side); lineVerts.Add(b - side);
            for (int k = 0; k < 4; k++) lineColors.Add(currentColor);
            lineIndices.Add(i); lineIndices.Add(i + 1); lineIndices.Add(i + 2);
            lineIndices.Add(i); lineIndices.Add(i + 2); lineIndices.Add(i + 3);
        }

        private void Circle(Vector3 c, float r)
        {
            const int segments = 20;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                Line(c + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * r, c + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * r);
            }
        }
    }
}
