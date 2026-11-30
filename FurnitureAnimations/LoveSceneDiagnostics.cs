using FurnitureAnimationsMod;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CompanionEmotionsMod
{
    public static class LoveSceneDiagnostics
    {
        public static void DumpContactDistances()
        {
            var uiFreePose = Global.code != null ? Global.code.uiFreePose : null;
            if (uiFreePose == null || !uiFreePose.gameObject.activeInHierarchy) return;

            var chars = new List<CharacterCustomization>();
            if (uiFreePose.characters != null && uiFreePose.characters.items != null)
            {
                for (int i = 0; i < uiFreePose.characters.items.Count; i++)
                {
                    var tr = uiFreePose.characters.items[i] as Transform;
                    if (tr == null || !tr.gameObject.activeInHierarchy) continue;
                    var cc = tr.GetComponent<CharacterCustomization>();
                    if (cc != null && !chars.Contains(cc)) chars.Add(cc);
                }
            }

            Plugin.Log?.LogInfo($"=== [LoveCalibrate F10] Active chars: {chars.Count} ===");

            for (int i = 0; i < chars.Count; i++)
            {
                var src = chars[i];
                var sRig = ExtractDiagnosticRig(src);

                for (int j = 0; j < chars.Count; j++)
                {
                    if (i == j) continue;
                    var tgt = chars[j];
                    var tRig = ExtractDiagnosticRig(tgt);

                    float dMouthMouth = Dist(sRig.Tongue, tRig.Tongue);
                    float dMouthVag = Dist(sRig.Tongue, tRig.Vag);
                    float dMouthPec = MinValid(DistPos(sRig.Tongue, tRig.LPecPos), DistPos(sRig.Tongue, tRig.RPecPos));
                    float dClitVag = Dist(sRig.Clit, tRig.Vag);

                    float dHandsMouth = MinValid(Dist(sRig.LHand, tRig.Tongue), Dist(sRig.RHand, tRig.Tongue));
                    float dHandsPec = MinValid(
                        MinValid(DistPos(sRig.LHand, tRig.LPecPos), DistPos(sRig.LHand, tRig.RPecPos)),
                        MinValid(DistPos(sRig.RHand, tRig.LPecPos), DistPos(sRig.RHand, tRig.RPecPos))
                    );
                    float dHandsThigh = MinValid(DistToThighs(sRig.LHand, tRig), DistToThighs(sRig.RHand, tRig));
                    float dHandsPelvis = MinValid(DistToPelvis(sRig.LHand, tRig), DistToPelvis(sRig.RHand, tRig));
                    float dHandsClit = MinValid(Dist(sRig.LHand, tRig.Clit), Dist(sRig.RHand, tRig.Clit));

                    Plugin.Log?.LogInfo(
                        $"[LoveCalibrate] {src.characterName} -> {tgt.characterName} | " +
                        $"Mouth->(Mouth={dMouthMouth:F3}m, Vag={dMouthVag:F3}m, Pec={dMouthPec:F3}m) | " +
                        $"Clit->Vag={dClitVag:F3}m | " +
                        $"Hands->(Mouth={dHandsMouth:F3}m, Pec={dHandsPec:F3}m, Thigh={dHandsThigh:F3}m, Pelvis={dHandsPelvis:F3}m, Clit={dHandsClit:F3}m)"
                    );
                }
            }
            Plugin.Log?.LogInfo("=== [LoveCalibrate F10] End ===");
        }

        private struct DiagRig
        {
            public Transform Tongue, LHand, RHand, Vag, Clit, Pelvis;
            public Transform LThigh, LShin, RThigh, RShin;
            public Vector3? LPecPos, RPecPos, PelvisSurfaceCenter;
        }

        private static DiagRig ExtractDiagnosticRig(CharacterCustomization cc)
        {
            var r = new DiagRig();
            Transform liveHip = null;
            Transform lPec = null, rPec = null;

            if (cc.bonesNeedSave != null)
            {
                foreach (Transform t in cc.bonesNeedSave)
                {
                    if (t == null) continue;
                    string n = t.name;
                    if (n.EndsWith("hip")) liveHip = t;
                    else if (n.EndsWith("tongue03")) r.Tongue = t;
                    else if (n.EndsWith("lMid2")) r.LHand = t;
                    else if (n.EndsWith("rMid2")) r.RHand = t;
                    else if (n.EndsWith("lPectoral")) lPec = t;
                    else if (n.EndsWith("rPectoral")) rPec = t;
                    else if (n.EndsWith("pelvis")) r.Pelvis = t;
                    else if (n.EndsWith("lThighBend")) r.LThigh = t;
                    else if (n.EndsWith("lShin")) r.LShin = t;
                    else if (n.EndsWith("rThighBend")) r.RThigh = t;
                    else if (n.EndsWith("rShin")) r.RShin = t;
                }
            }

            Transform root = liveHip != null ? liveHip : (cc.transform.childCount > 0 ? cc.transform.GetChild(0) : cc.transform);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                string n = t.name;
                if (r.Vag == null && n.EndsWith("Vagina")) r.Vag = t;
                else if (r.Clit == null && n.EndsWith("Clitoris")) r.Clit = t;
                else if (r.Tongue == null && n.EndsWith("tongue03")) r.Tongue = t;
            }

            Vector3 fwd = r.Pelvis != null ? r.Pelvis.forward : Vector3.forward;
            Vector3 up = r.Pelvis != null ? r.Pelvis.up : Vector3.up;
            Vector3 breastOffset = fwd * 0.07f - up * 0.02f;

            if (lPec != null) r.LPecPos = lPec.position + breastOffset;
            if (rPec != null) r.RPecPos = rPec.position + breastOffset;
            if (r.Pelvis != null) r.PelvisSurfaceCenter = r.Pelvis.position - fwd * 0.04f;

            return r;
        }

        private static float DistToThighs(Transform hand, DiagRig tgt)
        {
            if (hand == null) return -1f;
            float dL = DistToSegment(hand.position, tgt.LThigh, tgt.LShin);
            float dR = DistToSegment(hand.position, tgt.RThigh, tgt.RShin);
            float raw = MinValid(dL, dR);
            return raw >= 0f ? Mathf.Max(0f, raw - 0.08f) : -1f;
        }

        private static float DistToPelvis(Transform hand, DiagRig tgt)
        {
            if (hand == null || !tgt.PelvisSurfaceCenter.HasValue) return -1f;
            float raw = Vector3.Distance(hand.position, tgt.PelvisSurfaceCenter.Value);
            return Mathf.Max(0f, raw - 0.09f);
        }

        private static float DistToSegment(Vector3 p, Transform a, Transform b)
        {
            if (a == null || b == null) return -1f;
            Vector3 ab = b.position - a.position;
            float sqrLen = ab.sqrMagnitude;
            if (sqrLen < 1e-6f) return Vector3.Distance(p, a.position);
            float t = Mathf.Clamp01(Vector3.Dot(p - a.position, ab) / sqrLen);
            return Vector3.Distance(p, a.position + ab * t);
        }

        private static float MinValid(float a, float b)
        {
            if (a < 0f) return b;
            if (b < 0f) return a;
            return Mathf.Min(a, b);
        }

        private static float Dist(Transform a, Transform b) => (a != null && b != null) ? Vector3.Distance(a.position, b.position) : -1f;

        private static float DistPos(Transform a, Vector3? b) => (a != null && b.HasValue) ? Vector3.Distance(a.position, b.Value) : -1f;
    }

    public class PelvisConflictTracer : MonoBehaviour
    {
        private static Vector3 _lastRootPos;
        private static Vector3 _lastHipPos;
        private static Transform _cachedHip;
        private static CharacterCustomization _cachedActor;

        private void Update() => CheckPhase("Update");
        private void LateUpdate() => CheckPhase("LateUpdate");

        private static void CheckPhase(string phase)
        {
            if (_cachedActor == null)
            {
                foreach (var c in UnityEngine.Object.FindObjectsOfType<CharacterCustomization>())
                {
                    if (c != null && c.characterName == "Miss P")
                    {
                        _cachedActor = c;
                        _cachedHip = c.GetComponentsInChildren<Transform>(true)
                            .FirstOrDefault(t => t.name == "hip" || t.name == "pelvis" || t.name == "Pelvis");

                        var comps = c.GetComponents<Component>()
                            .Select(comp => comp == null ? "null" : comp.GetType().Name);
                        Plugin.Log?.LogInfo($"[PelvisConflict] Miss P root components: {string.Join(", ", comps)}");

                        var anim = c.GetComponentInChildren<Animator>();
                        if (anim != null)
                        {
                            Plugin.Log?.LogInfo($"[PelvisConflict] Animator: enabled={anim.enabled}, applyRootMotion={anim.applyRootMotion}");
                        }
                        break;
                    }
                }
            }

            if (_cachedActor == null) return;

            Vector3 rootPos = _cachedActor.transform.position;
            Vector3 hipPos = _cachedHip != null ? _cachedHip.position : rootPos;

            if (Vector3.Distance(rootPos, _lastRootPos) > 0.05f || Vector3.Distance(hipPos, _lastHipPos) > 0.05f)
            {
                Plugin.Log?.LogInfo(
                    $"[PelvisConflict] frame={Time.frameCount} phase={phase} | " +
                    $"root={rootPos:F3} | hip={hipPos:F3}"
                );
                _lastRootPos = rootPos;
                _lastHipPos = hipPos;
            }
        }
    }

}
