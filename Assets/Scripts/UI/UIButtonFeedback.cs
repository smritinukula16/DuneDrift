using DuneDrift.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DuneDrift.UI
{
    /// <summary>Press squash and click sound for buttons. Uses unscaled time, so it works while paused.</summary>
    [RequireComponent(typeof(Button))]
    public sealed class UIButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private float target = 1f;
        private float scale = 1f;

        private void Awake() => GetComponent<Button>().onClick.AddListener(() => { if (AudioManager.Instance != null) AudioManager.Instance.PlayButton(); });
        private void OnDisable() { target = scale = 1f; transform.localScale = Vector3.one; }

        public void OnPointerDown(PointerEventData e) => target = 0.94f;
        public void OnPointerUp(PointerEventData e) => target = 1f;
        public void OnPointerExit(PointerEventData e) => target = 1f;

        private void Update()
        {
            if (Mathf.Approximately(scale, target)) return;
            scale = Mathf.MoveTowards(scale, target, Time.unscaledDeltaTime * 2.5f);
            transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
