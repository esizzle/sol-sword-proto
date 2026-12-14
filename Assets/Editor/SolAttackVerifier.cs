using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Sol.Combat;
using Sol.Training;

namespace Sol.EditorTools
{
    /// <summary>
    /// Edit-mode simulation of every attack against the training dummy using the real CombatController,
    /// SwordAnimator and SwordHitDetection. Checks that all 15 attacks connect at a normal fighting distance,
    /// that they miss out of range and when the target is off to the side, that upper/lower attacks hit the
    /// head/legs, that each attack damages at most once, and that results don't depend on frame rate.
    /// </summary>
    public static class SolAttackVerifier
    {
        const float FightingDistance = 1.4f;
        const float OutOfRangeDistance = 3.0f;
        static readonly float[] FrameRates = { 15f, 30f, 60f, 144f, 240f };

        public static bool Run(out string report)
        {
            var sb = new StringBuilder();
            bool ok = true;

            if (EditorSceneManager.GetActiveScene().path != SolPrototypeSetup.ScenePath)
                EditorSceneManager.OpenScene(SolPrototypeSetup.ScenePath, OpenSceneMode.Single);

            var combat = Object.FindFirstObjectByType<CombatController>();
            var dummy = Object.FindFirstObjectByType<TrainingDummy>();
            if (combat == null || dummy == null || combat.Library == null)
            {
                report = "[SOL Verify] FAILED: scene is missing the player, dummy or attack library.";
                return false;
            }

            // Scene wiring checks.
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                string ns = mb != null ? mb.GetType().Namespace : null;
                if (ns == null || !ns.StartsWith("Sol")) continue;
                var so = new SerializedObject(mb);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_Script") continue;
                    if (it.name == "previewAttack" || it.name == "viewCamera" || it.name == "instigator") continue;
                    if (it.objectReferenceValue == null && it.depth == 0)
                    {
                        ok = false;
                        sb.AppendLine($"  FAIL unassigned reference {mb.GetType().Name}.{it.name} on '{mb.name}'");
                    }
                }
            }

            var player = combat.transform;
            var hd = player.GetComponentInChildren<SwordHitDetection>();
            SetBool(dummy, "logHits", false);
            if (hd != null) SetBool(hd, "drawGizmos", false);

            var hits = new List<DamageInfo>();
            combat.HitLanded += hits.Add;

            sb.AppendLine("[SOL Verify] Attack verification report");
            sb.AppendLine($"Fighting distance {FightingDistance} m (camera to dummy centre), out-of-range {OutOfRangeDistance} m.");
            sb.AppendLine("Range scan: one char per 0.1 m from 0.6 m to 2.6 m  (# = hit, . = miss)");
            sb.AppendLine();
            sb.AppendLine("Attack            Region@1.4m   Dmg  Total(s)  60fps range scan              fps-consistent");

            int found = 0;
            foreach (AttackIntensity inten in System.Enum.GetValues(typeof(AttackIntensity)))
            foreach (AttackDirection dir in System.Enum.GetValues(typeof(AttackDirection)))
            {
                AttackData atk = combat.Library.Get(dir, inten);
                if (atk == null) { sb.AppendLine($"{inten} {dir}: MISSING"); ok = false; continue; }
                found++;

                // Frame-rate consistency at fighting distance.
                string region60 = null;
                bool consistent = true;
                string perFps = "";
                foreach (float fps in FrameRates)
                {
                    var r = Simulate(combat, player, hits, dir, inten, new Vector3(0f, 0f, -FightingDistance), 1f / fps);
                    if (r.Count > 1) { ok = false; sb.AppendLine($"  FAIL {atk.DisplayName}: damaged {r.Count} times in one attack at {fps} fps"); }
                    string reg = r.Count > 0 ? r[0].Region.ToString() : "MISS";
                    perFps += $"{fps}:{reg} ";
                    if (fps == 60f) region60 = reg;
                    else if (region60 != null && reg != region60) consistent = false;
                    if (r.Count == 0) { ok = false; }
                    if (r.Count > 0 && !Mathf.Approximately(r[0].Amount, atk.damage)) ok = false;
                }
                // Also compare 15/30 against the 60 fps region after the fact.
                foreach (var part in perFps.Split(' '))
                    if (part.Length > 0 && !part.EndsWith(":" + region60)) consistent = false;

                // Range scan at 60 fps.
                var scan = new StringBuilder();
                for (float d = 0.6f; d <= 2.601f; d += 0.1f)
                    scan.Append(Simulate(combat, player, hits, dir, inten, new Vector3(0f, 0f, -d), 1f / 60f).Count > 0 ? '#' : '.');

                sb.AppendLine($"{atk.DisplayName,-17} {region60,-12} {atk.damage,5:0}  {atk.TotalDuration,7:0.00}  {scan,-30} {(consistent ? "yes" : "NO  " + perFps)}");

                // Expectations.
                if (region60 == "MISS") { ok = false; sb.AppendLine($"  FAIL {atk.DisplayName}: misses at fighting distance"); }
                if (dir == AttackDirection.Upper && region60 != nameof(BodyRegion.Head)) { ok = false; sb.AppendLine($"  FAIL {atk.DisplayName}: expected Head"); }
                if (dir == AttackDirection.Lower && region60 != nameof(BodyRegion.LeftLeg) && region60 != nameof(BodyRegion.RightLeg)) { ok = false; sb.AppendLine($"  FAIL {atk.DisplayName}: expected a leg"); }
                if (!consistent) sb.AppendLine($"  WARN {atk.DisplayName}: first region differs between frame rates ({perFps.Trim()})");

                var far = Simulate(combat, player, hits, dir, inten, new Vector3(0f, 0f, -OutOfRangeDistance), 1f / 60f);
                if (far.Count > 0) { ok = false; sb.AppendLine($"  FAIL {atk.DisplayName}: hit at {OutOfRangeDistance} m (should miss)"); }
            }

            // Swing past the dummy without contact: thrusts with the dummy well off to the side must miss.
            foreach (AttackIntensity inten in System.Enum.GetValues(typeof(AttackIntensity)))
            {
                var side = Simulate(combat, player, hits, AttackDirection.Forward, inten, new Vector3(0.9f, 0f, -FightingDistance), 1f / 60f);
                if (side.Count > 0) { ok = false; sb.AppendLine($"  FAIL {inten} Forward hit a dummy 0.9 m to the side"); }
            }

            // Intensity ordering.
            foreach (AttackDirection dir in System.Enum.GetValues(typeof(AttackDirection)))
            {
                var l = combat.Library.Get(dir, AttackIntensity.Light);
                var n = combat.Library.Get(dir, AttackIntensity.Normal);
                var h = combat.Library.Get(dir, AttackIntensity.Heavy);
                if (l == null || n == null || h == null) continue;
                if (!(l.damage < n.damage && n.damage < h.damage)) { ok = false; sb.AppendLine($"  FAIL {dir}: damage not Light < Normal < Heavy"); }
                if (!(l.TotalDuration < n.TotalDuration && n.TotalDuration < h.TotalDuration)) { ok = false; sb.AppendLine($"  FAIL {dir}: duration not Light < Normal < Heavy"); }
                if (!(l.windUpDuration < n.windUpDuration && n.windUpDuration < h.windUpDuration)) { ok = false; sb.AppendLine($"  FAIL {dir}: wind-up not Light < Normal < Heavy"); }
            }

            if (found != 15) { ok = false; sb.AppendLine($"  FAIL only {found}/15 attacks defined"); }

            combat.HitLanded -= hits.Add;
            sb.AppendLine();
            sb.AppendLine(ok ? "[SOL Verify] RESULT: PASS" : "[SOL Verify] RESULT: FAIL");
            report = sb.ToString();

            // Discard the test's changes to the scene.
            EditorSceneManager.OpenScene(SolPrototypeSetup.ScenePath, OpenSceneMode.Single);
            return ok;
        }

        static List<DamageInfo> Simulate(CombatController combat, Transform player, List<DamageInfo> sink,
            AttackDirection dir, AttackIntensity inten, Vector3 position, float dt)
        {
            player.SetPositionAndRotation(position, Quaternion.identity);
            Physics.SyncTransforms();
            sink.Clear();

            if (!combat.TryStartAttack(dir, inten)) return new List<DamageInfo>(sink);
            int guard = 0;
            while (combat.State != CombatState.Idle && guard++ < 10000)
                combat.Tick(dt);
            return new List<DamageInfo>(sink);
        }

        static void SetBool(Object target, string prop, bool value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(prop);
            if (p == null) return;
            p.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
