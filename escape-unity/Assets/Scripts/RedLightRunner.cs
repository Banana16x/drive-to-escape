using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Red-light running: drive into a junction that has traffic lights while they are red for the way the
    /// car is going, at speed, and it counts - a few points each, and a big prize for five in a row without
    /// stopping. The lights are real: the cross traffic has green and is coming through. Stopping, or going
    /// too long without another, loses the streak (running a green or an amber neither helps nor hurts).
    /// </summary>
    public class RedLightRunner : MonoBehaviour
    {
        public const int RedBonus = 15, StreakBonus = 150, StreakLength = 5;
        public const float MinSpeed = 10f, StopSpeed = 4f, StopFor = 0.6f, StreakLasts = 20f;

        Vector2Int _lastTile = new Vector2Int(-1, -1);
        readonly System.Collections.Generic.Dictionary<Vector2Int, float> _ranAt = new();     // when each junction last counted
        Car _lastCar;
        int _teleports;
        float _slow, _lastRed = -99f;

        /// <summary>Reds run in a row so far.</summary>
        public int Streak { get; private set; }
        public int Total { get; private set; }

        /// <summary>A red has been run: how many in a row that makes (StreakLength = the big one).</summary>
        public event System.Action<int> RanRed;

        public static bool IsJunction(Vector2Int tile) => tile.x % World.Block == 0 && tile.y % World.Block == 0;

        /// <summary>Does driving into a junction like this count as running a red?</summary>
        public static bool Counts(bool hasLights, bool redForUs, float speed) => hasLights && redForUs && speed >= MinSpeed;

        /// <summary>
        /// Can a junction count again? One that has not counted yet can; one that has, only after the lights have been
        /// right round (or circling one corner - or going to and fro between two - would pay for ever).
        /// </summary>
        public static bool CountsAgain(bool ranBefore, float sinceThen) => !ranBefore || sinceThen >= StreetProps.LightCycle;

        /// <summary>What the nth red in a row pays.</summary>
        public static int PrizeFor(int nth) => nth >= StreakLength ? RedBonus + StreakBonus : RedBonus;

        public void Tick(float dt, PlayerCar car)
        {
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull)
            {
                Streak = 0;
                _lastTile = new Vector2Int(-1, -1);
                _lastCar = car;
                return;
            }
            // Stopped (or all but): the streak is over. So is it if the last red was a long time ago.
            _slow = car.Speed < StopSpeed ? _slow + dt : 0f;
            if (Streak > 0 && (_slow > StopFor || Time.time - _lastRed > StreakLasts))
                Streak = 0;
            var tile = World.TileOf(car.transform.position);
            bool moved = car == _lastCar && car.TeleportCount == _teleports;      // (driven here, not put down here)
            _lastCar = car;
            _teleports = car.TeleportCount;
            if (tile == _lastTile)
                return;
            bool entered = moved && _lastTile.x >= 0 && IsJunction(tile) && !car.Hopping;
            _lastTile = tile;
            if (!entered)
                return;
            var v = car.Velocity;
            bool alongX = Mathf.Abs(v.x) > Mathf.Abs(v.z);
            if (!Counts(StreetProps.HasLights(tile), StreetProps.Red(alongX), car.Speed))
                return;
            bool before = _ranAt.TryGetValue(tile, out float ranAt);
            if (!CountsAgain(before, Time.time - ranAt))
                return;
            _ranAt[tile] = Time.time;
            Streak++;
            Total++;
            _lastRed = Time.time;
            int made = Streak;
            if (Streak >= StreakLength)
                Streak = 0;                 // (the big one: start counting again)
            RanRed?.Invoke(made);
        }
    }
}
