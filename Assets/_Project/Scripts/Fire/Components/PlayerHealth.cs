using System;
using Project.Core;
using UnityEngine;

namespace Project.Fire
{
    public enum DeathCause { None, Flames, Smoke }

    /// <summary>
    /// Heat damage from a fire source (pure, tested): inside the flames = contact burns (25-60 hp/s with
    /// intensity); within 1.5 m of the flames = radiant heat, falling off with the square of the distance to the
    /// flame edge and scaled by intensity; further away = none.
    /// </summary>
    public static class HeatModel
    {
        public const float RadiantZone = 1.5f;
        public const float MaxRate = 70f;

        /// <summary>Radius of the flames of a source of this base radius at this intensity (0..1).</summary>
        public static float FlameRadius(float baseRadius, float intensity) => Mathf.Max(0.1f, baseRadius) * (0.6f + 0.8f * Mathf.Clamp01(intensity));

        /// <summary>Health points lost per second at a horizontal distance from the centre of one source.</summary>
        public static float DamageRate(float distance, float flameRadius, float intensity)
        {
            intensity = Mathf.Clamp01(intensity);
            if (intensity <= 0f) return 0f;
            if (distance <= flameRadius) return 25f + 35f * intensity;
            float d = distance - flameRadius;
            if (d >= RadiantZone) return 0f;
            float k = 1f - d / RadiantZone;
            return 8f * intensity * k * k;
        }

        /// <summary>Total heat damage rate at a world position from every burning node (allocation-free).</summary>
        public static float RateAt(FireSystem fs, Vector3 p, int[] buffer)
        {
            if (fs == null || fs.Sim == null) return 0f;
            int n = fs.BurningNodesInCone(p + Vector3.up * 0.9f, Vector3.up, 6f, 180f, buffer);
            float rate = 0f;
            for (int i = 0; i < n; i++)
            {
                int node = buffer[i];
                Vector3 pos = fs.Sim.Position(node);
                if (Mathf.Abs(pos.y - p.y) > 2.5f) continue; // another storey
                float dx = pos.x - p.x, dz = pos.z - p.z;
                var fo = fs.OwnerOf(node);
                float baseR = fo != null && fo.fuelType != null ? fo.fuelType.flameRadius : 0.3f;
                float intensity = fs.Sim.Intensity(node);
                rate += DamageRate(Mathf.Sqrt(dx * dx + dz * dz), FlameRadius(baseR, intensity), intensity);
            }
            return Mathf.Min(rate, MaxRate);
        }
    }

    /// <summary>
    /// The player's health (0-100): heat from every burning source (HeatModel) plus smoke exposure
    /// (PlayerSmokeSensor dose), in one value. 10 Hz, allocation-free. At 0 the player dies (cause = whichever
    /// did more damage); the scenario fails and the HUD shows the death screen. Guided mode takes 60 % damage.
    /// Lives next to PlayerSmokeSensor (added by it), so it works in first person, third person and VR.
    /// </summary>
    public sealed class PlayerHealth : MonoBehaviour, ITickable
    {
        readonly int[] _nodes = new int[32];
        float _heat;
        float _lastLog = -100f;

        public static PlayerHealth Instance { get; private set; }

        public float Health { get; private set; } = 100f;
        public float Health01 => Health / 100f;
        /// <summary>Health lost to heat so far.</summary>
        public float HeatDamage => _heat;
        /// <summary>Health lost to smoke so far.</summary>
        public float SmokeDamage { get; private set; }
        /// <summary>Heat damage per second right now (0 when clear of every fire).</summary>
        public float HeatRate { get; private set; }
        public bool IsDead { get; private set; }
        public DeathCause Cause { get; private set; }
        /// <summary>Tests / cinematics: no damage while true.</summary>
        public bool Invulnerable { get; set; }

        public event Action<DeathCause> Died;

        public static float DifficultyScale => GameSession.Mode == TrainingMode.Guided ? 0.6f : 1f;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }
        void OnEnable() => TickHub.Register(this);
        void OnDisable() => TickHub.Unregister(this);

        public void Tick(float dt)
        {
            if (IsDead) return;
            var body = PlayerLocator.Body;
            float rate = body != null && !Invulnerable ? HeatModel.RateAt(FireSystem.Instance, body.position, _nodes) * DifficultyScale : 0f;
            HeatRate = rate;
            _heat += rate * dt;
            var sensor = PlayerSmokeSensor.Instance;
            SmokeDamage = sensor != null && !Invulnerable ? sensor.Dose * 100f : SmokeDamage;
            Health = Mathf.Clamp(100f - _heat - SmokeDamage, 0f, 100f);
            if (rate > 0f && Time.time - _lastLog > 5f)
            {
                _lastLog = Time.time;
                DecisionLog.Shared.Add("HEAT_DAMAGE", "Too close to the fire: " + Mathf.RoundToInt(rate) + " hp/s, health " + Mathf.RoundToInt(Health), DecisionSeverity.Warning, "Health");
            }
            if (Health > 0f) return;
            IsDead = true;
            HeatRate = 0f;
            Cause = _heat >= SmokeDamage ? DeathCause.Flames : DeathCause.Smoke;
            DecisionLog.Shared.Add("PLAYER_DEAD", Cause == DeathCause.Flames ? "Killed by the flames" : "Overcome by smoke", DecisionSeverity.Critical, "Health");
            Died?.Invoke(Cause);
        }
    }
}
