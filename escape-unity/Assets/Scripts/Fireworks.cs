using UnityEngine;

namespace Escape
{
    /// <summary>
    /// When the game clock strikes midnight, a 20 s fireworks show goes up over the
    /// nearest neighbourhood: rockets streak up and burst in coloured sparks with a bang.
    /// Drive under a burst for a little bonus.
    /// </summary>
    public class Fireworks : MonoBehaviour
    {
        const float ShowLength = 20f;
        static readonly Color[] Colours = { Palette.Hex("FF3B3B"), Palette.Hex("3BFF6B"), Palette.Hex("FFD23B"), Palette.Hex("3BB8FF"), Palette.Hex("FF5AD9"), Color.white };

        public event System.Action Started;
        public event System.Action UnderBurst;

        float _lastHour = -1f, _left, _next;
        Vector3 _centre;
        float _bonusReady;

        public bool Showing => _left > 0f;

        public void Tick(float dt, Vector3 player, bool allowed)
        {
            float hour = DayNight.Hour;
            if (!allowed)
            {
                _lastHour = hour;
                return;
            }
            // The clock wrapping past 24 -> 0 is midnight.
            if (_lastHour >= 0f && hour < _lastHour && _lastHour > 20f && hour < 4f)
            {
                _left = ShowLength;
                _centre = player;
                Started?.Invoke();
            }
            _lastHour = hour;
            if (_left <= 0f)
                return;
            _left -= dt;
            if ((_next -= dt) > 0f)
                return;
            _next = Random.Range(0.25f, 0.7f);
            // The show follows you loosely, so you can drive underneath it.
            _centre = Vector3.Lerp(_centre, player, 0.15f);
            var at = _centre + new Vector3(Random.Range(-35f, 35f), Random.Range(14f, 22f), Random.Range(-35f, 35f));
            var c = Colours[Random.Range(0, Colours.Length)];
            Beams.Bolt(new Vector3(at.x, 0.5f, at.z), at, Color.Lerp(c, Color.white, 0.6f), 0.35f);   // the rocket's trail
            for (int i = 0; i < 3; i++)
                Effects.Sparkle(at + Random.insideUnitSphere * 1.5f, c, 40, 9f);
            Sound.Play(Sfx.Pop, at, 1f, Random.Range(0.4f, 0.7f));
            var flat = new Vector3(at.x - player.x, 0f, at.z - player.z);
            if (flat.magnitude < 12f && Time.time > _bonusReady)
            {
                _bonusReady = Time.time + 1.5f;
                UnderBurst?.Invoke();
            }
        }
    }
}
