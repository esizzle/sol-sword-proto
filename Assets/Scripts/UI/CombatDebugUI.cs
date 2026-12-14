using System.Text;
using TMPro;
using UnityEngine;
using Sol.Combat;
using Sol.Player;
using Sol.Training;

namespace Sol.UI
{
    /// <summary>Toggleable on-screen combat debugging panel (F1 / View button).</summary>
    public class CombatDebugUI : MonoBehaviour
    {
        [SerializeField] CombatController combat;
        [SerializeField] PlayerInputHandler input;
        [SerializeField] TrainingDummy dummy;
        [SerializeField] GameObject panel;
        [SerializeField] TextMeshProUGUI text;
        [SerializeField] bool visibleOnStart = true;
        [SerializeField, Range(0, 10)] int recentHitsShown = 5;

        float _lastDamage;
        BodyRegion _lastRegion = BodyRegion.Unknown;
        float _totalDamage;
        int _hits;
        int _misses;
        readonly StringBuilder _sb = new StringBuilder(512);

        void OnEnable()
        {
            if (combat != null)
            {
                combat.HitLanded += OnHit;
                combat.AttackResolved += OnResolved;
            }
            if (input != null) input.DebugTogglePressed += Toggle;
        }

        void OnDisable()
        {
            if (combat != null)
            {
                combat.HitLanded -= OnHit;
                combat.AttackResolved -= OnResolved;
            }
            if (input != null) input.DebugTogglePressed -= Toggle;
        }

        void Start()
        {
            if (panel != null) panel.SetActive(visibleOnStart);
        }

        public void Toggle()
        {
            if (panel != null) panel.SetActive(!panel.activeSelf);
        }

        void OnHit(DamageInfo info)
        {
            _lastDamage = info.Amount;
            _lastRegion = info.Region;
            _totalDamage += info.Amount;
        }

        void OnResolved(AttackData attack, bool connected)
        {
            if (connected) _hits++;
            else _misses++;
        }

        void Update()
        {
            if (panel == null || !panel.activeSelf || text == null || combat == null) return;

            AttackData shown = combat.CurrentAttack != null ? combat.CurrentAttack : combat.LastAttack;
            _sb.Clear();
            _sb.Append("<b>COMBAT DEBUG</b>  <size=80%>(F1 / View to hide)</size>\n");
            _sb.Append("State:      ").Append(StateLabel(combat.State));
            if (combat.State != CombatState.Idle) _sb.Append($"  {combat.PhaseProgress * 100f:0}%");
            _sb.Append('\n');
            _sb.Append("Direction:  ").Append(shown != null ? shown.direction.ToString() : "-").Append('\n');
            _sb.Append("Intensity:  ").Append(shown != null ? shown.intensity.ToString() : "-").Append('\n');
            if (input != null)
                _sb.Append("<color=#888>Held:       ").Append(input.HeldIntensity).Append(' ').Append(input.HeldDirection).Append("</color>\n");
            _sb.Append("Last dmg:   ").Append(_lastDamage.ToString("0.#")).Append('\n');
            _sb.Append("Last region:").Append(' ').Append(_lastRegion).Append('\n');
            _sb.Append("Total dmg:  ").Append(_totalDamage.ToString("0.#")).Append('\n');
            _sb.Append("Hits:       ").Append(_hits).Append('\n');
            _sb.Append("Misses:     ").Append(_misses).Append('\n');

            if (dummy != null && recentHitsShown > 0 && dummy.RecentHits.Count > 0)
            {
                _sb.Append("<size=80%><color=#aaa>");
                int start = Mathf.Max(0, dummy.RecentHits.Count - recentHitsShown);
                for (int i = dummy.RecentHits.Count - 1; i >= start; i--)
                    _sb.Append('\n').Append(dummy.RecentHits[i].ToString());
                _sb.Append("</color></size>");
            }

            text.text = _sb.ToString();
        }

        static string StateLabel(CombatState s)
        {
            switch (s)
            {
                case CombatState.WindUp: return "<color=#ffb347>Wind-up</color>";
                case CombatState.Active: return "<color=#ff4040>Active</color>";
                case CombatState.Recovery: return "<color=#7fb3ff>Recovery</color>";
                default: return "Idle";
            }
        }
    }
}
