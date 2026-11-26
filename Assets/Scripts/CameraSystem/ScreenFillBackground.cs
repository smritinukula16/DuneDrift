using UnityEngine;

namespace DuneDrift.CameraSystem
{
    /// <summary>
    /// Keeps a SpriteRenderer (e.g. the sky gradient) stretched to cover the whole view of the parent
    /// orthographic camera, regardless of aspect ratio or orthographic size.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class ScreenFillBackground : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [Tooltip("Extra coverage factor so edges never show during camera motion.")]
        [SerializeField, Min(1f)] private float overscan = 1.05f;

        private SpriteRenderer spriteRenderer;

        private void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            if (targetCamera == null) targetCamera = GetComponentInParent<Camera>();
        }

        private void LateUpdate()
        {
            if (targetCamera == null || spriteRenderer.sprite == null) return;

            float height = targetCamera.orthographicSize * 2f * overscan;
            float width = height * targetCamera.aspect;
            Vector2 size = spriteRenderer.sprite.bounds.size;
            if (size.x <= 0f || size.y <= 0f) return;

            transform.localScale = new Vector3(width / size.x, height / size.y, 1f);
        }
    }
}
