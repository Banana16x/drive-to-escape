using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Escape
{
    /// <summary>
    /// Menu juice: a button that slides out, grows a little and lights its accent when
    /// hovered or selected (mouse, keys or pad), and can pulse gently to draw the eye.
    /// Runs on unscaled time so it works on the pause screen too.
    /// </summary>
    public class UiHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public Vector2 Slide = new(14f, 0f);
        public float Grow = 0.04f;
        public float Pulse;                  // 0 = none; otherwise how much it breathes
        public Graphic Accent;               // brightened while hot
        public Graphic Background;
        public Color BackgroundNormal, BackgroundHot;

        RectTransform _rt;
        Vector2 _home;
        bool _over, _selected;
        float _hot;

        void Awake() => _rt = (RectTransform)transform;

        // After the menu has placed it (it is added before or after positioning).
        void Start() => _home = _rt.anchoredPosition;

        public void OnPointerEnter(PointerEventData e)
        {
            _over = true;
            Sound.Play(Sfx.Click, null, 0.25f, 1.6f);
        }

        public void OnPointerExit(PointerEventData e) => _over = false;
        public void OnSelect(BaseEventData e) => _selected = true;
        public void OnDeselect(BaseEventData e) => _selected = false;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _hot = Mathf.MoveTowards(_hot, _over || _selected ? 1f : 0f, dt * 7f);
            float ease = _hot * _hot * (3f - 2f * _hot);
            if (Slide != Vector2.zero)
                _rt.anchoredPosition = _home + Slide * ease;     // (never touch buttons a layout group places)
            float pulse = Pulse > 0f ? Mathf.Sin(Time.unscaledTime * 3.2f) * Pulse : 0f;
            _rt.localScale = Vector3.one * (1f + Grow * ease + pulse);
            if (Accent != null)
            {
                var c = Accent.color;
                c.a = Mathf.Lerp(0.55f, 1f, ease);
                Accent.color = c;
            }
            if (Background != null)
                Background.color = Color.Lerp(BackgroundNormal, BackgroundHot, ease);
        }
    }
}
