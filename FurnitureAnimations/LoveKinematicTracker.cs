using System;
using System.Collections.Generic;
using UnityEngine;

namespace FurnitureAnimations
{
    public static class LoveKinematicBridge
    {
        // source, sourceZone, target, targetZone, distance, relativeSpeed
        public static event Action<CharacterCustomization, string, CharacterCustomization, string, float, float> OnProximitySample;

        // source, sourceZone, target, targetZone, intensity (0..1)
        public static event Action<CharacterCustomization, string, CharacterCustomization, string, float> OnImpactSample;

        internal static void RaiseSample(
            CharacterCustomization source,
            string sourceZone,
            CharacterCustomization target,
            string targetZone,
            float distance,
            float relativeSpeed)
        {
            OnProximitySample?.Invoke(source, sourceZone, target, targetZone, distance, relativeSpeed);
        }

        internal static void RaiseImpact(
            CharacterCustomization source,
            string sourceZone,
            CharacterCustomization target,
            string targetZone,
            float intensity)
        {
            OnImpactSample?.Invoke(source, sourceZone, target, targetZone, intensity);
        }
    }

    public static class LoveKinematicTracker
    {
        private class CharacterRigCache
        {
            public Transform TongueTip; // tongue03
            public Transform LeftHand, RightHand;
            public Transform LeftFoot, RightFoot;
            public Transform Vagina, Clitoris, Pelvis;
            public Transform LeftPectoral, RightPectoral;
            public Transform LeftThighBend, LeftShin, RightThighBend, RightShin;
        }

        private static readonly Dictionary<CharacterCustomization, CharacterRigCache> _rigCache =
            new Dictionary<CharacterCustomization, CharacterRigCache>();

        private static readonly Dictionary<string, Vector3> _prevRelVectors =
            new Dictionary<string, Vector3>();

        private static readonly List<CharacterCustomization> _freePoseBuffer =
            new List<CharacterCustomization>();

        // Смещения и радиусы объёмных зон для приведения дистанции к поверхности кожи
        private const float PelvisBackOffset = 0.04f; // Сдвиг центра таза на 4 см назад к ягодицам
        private const float PelvisSurfaceRadius = 0.09f; // Средний радиус мягких тканей таза/ягодиц
        private const float ThighSurfaceRadius = 0.08f; // Средний радиус мягких тканей бедра

        private static float _nextFurnitureSampleTime;
        private static float _nextFreePoseSampleTime;
        private const float SampleInterval = 0.05f; // 20 Гц
        private const float MaxScanDistance = 0.45f;

        private static readonly Dictionary<string, float> _impactCooldowns = new Dictionary<string, float>();
        private const float PainContactRadius = 0.06f;
        private const float MinImpactSpeed = 0.65f;
        private const float MaxImpactSpeed = 2.40f;
        private const float ImpactCooldown = 0.35f;


        public static void Tick(Dictionary<Furniture, List<FurnitureMultiSeatManager.SeatSlot>> furnitureSlots)
        {
            if (Time.time < _nextFurnitureSampleTime) return;
            float dt = Mathf.Max(0.01f, Time.time - (_nextFurnitureSampleTime - SampleInterval));
            _nextFurnitureSampleTime = Time.time + SampleInterval;

            foreach (var kvp in furnitureSlots)
            {
                var slots = kvp.Value;
                if (slots == null || slots.Count < 2) continue;

                for (int i = 0; i < slots.Count; i++)
                {
                    var srcChar = slots[i]?.Character;
                    if (srcChar == null) continue;
                    var srcRig = GetOrBuildRig(srcChar);

                    for (int j = 0; j < slots.Count; j++)
                    {
                        if (i == j) continue;
                        var tgtChar = slots[j]?.Character;
                        if (tgtChar == null) continue;
                        var tgtRig = GetOrBuildRig(tgtChar);

                        EvaluatePair(srcChar, srcRig, tgtChar, tgtRig, dt);
                    }
                }
            }
        }

        public static void TickFreePose()
        {
            if (Global.code == null || Global.code.uiFreePose == null || !Global.code.uiFreePose.gameObject.activeInHierarchy)
                return;

            if (Time.time < _nextFreePoseSampleTime) return;
            float dt = Mathf.Max(0.01f, Time.time - (_nextFreePoseSampleTime - SampleInterval));
            _nextFreePoseSampleTime = Time.time + SampleInterval;

            _freePoseBuffer.Clear();
            var uiFreePose = Global.code.uiFreePose;

            if (uiFreePose.characters != null && uiFreePose.characters.items != null)
            {
                for (int i = 0; i < uiFreePose.characters.items.Count; i++)
                {
                    var tr = uiFreePose.characters.items[i] as Transform;
                    if (tr == null || !tr.gameObject.activeInHierarchy) continue;
                    var cc = tr.GetComponent<CharacterCustomization>();
                    if (cc != null && !_freePoseBuffer.Contains(cc))
                        _freePoseBuffer.Add(cc);
                }
            }

            if (uiFreePose.selectedCharacter != null)
            {
                var selCc = uiFreePose.selectedCharacter.GetComponent<CharacterCustomization>();
                if (selCc != null && !_freePoseBuffer.Contains(selCc))
                    _freePoseBuffer.Add(selCc);
            }

            if (_freePoseBuffer.Count < 2) return;

            for (int i = 0; i < _freePoseBuffer.Count; i++)
            {
                var srcChar = _freePoseBuffer[i];
                var srcRig = GetOrBuildRig(srcChar);

                for (int j = 0; j < _freePoseBuffer.Count; j++)
                {
                    if (i == j) continue;
                    var tgtChar = _freePoseBuffer[j];
                    var tgtRig = GetOrBuildRig(tgtChar);

                    EvaluatePair(srcChar, srcRig, tgtChar, tgtRig, dt);
                }
            }
        }

        private static void EvaluatePair(
            CharacterCustomization src, CharacterRigCache srcRig,
            CharacterCustomization tgt, CharacterRigCache tgtRig,
            float dt)
        {
            for (int k = 0; k < LoveSensorCatalog.ActivePairs.Count; k++)
            {
                var pair = LoveSensorCatalog.ActivePairs[k];
                Vector3? prelimTgt = ResolveZonePos(tgtRig, pair.TargetZone, null);
                Vector3? srcPos = ResolveZonePos(srcRig, pair.SourceZone, prelimTgt);
                Vector3? tgtPos = ResolveZonePos(tgtRig, pair.TargetZone, srcPos);

                if (!srcPos.HasValue || !tgtPos.HasValue) continue;

                Vector3 relVec = srcPos.Value - tgtPos.Value;
                string key = $"{src.GetInstanceID()}_{pair.SourceZone}_{tgt.GetInstanceID()}_{pair.TargetZone}";

                Vector3 prevRel = _prevRelVectors.TryGetValue(key, out Vector3 v) ? v : relVec;
                _prevRelVectors[key] = relVec;

                float surfaceRadius = GetZoneSurfaceRadius(pair.TargetZone);
                float dist = Mathf.Max(0f, relVec.magnitude - surfaceRadius);
                float prevDist = Mathf.Max(0f, prevRel.magnitude - surfaceRadius);

                if (dist <= MaxScanDistance || prevDist <= MaxScanDistance)
                {
                    float relativeSpeed = Vector3.Distance(relVec, prevRel) / dt;
                    LoveKinematicBridge.RaiseSample(src, pair.SourceZone, tgt, pair.TargetZone, dist, relativeSpeed);
                }

                // Проверка болевого импульса (шлепок или пощёчина)
                if (pair.SourceZone == "Hands" &&
                    (pair.TargetZone == "Pectorals" || pair.TargetZone == "Thighs" || pair.TargetZone == "Pelvis" || pair.TargetZone == "Mouth"))
                {
                    float closingSpeed = (prevDist - dist) / dt;
                    if (dist <= PainContactRadius && closingSpeed >= MinImpactSpeed)
                    {
                        if (!_impactCooldowns.TryGetValue(key, out float nextAllowed) || Time.time >= nextAllowed)
                        {
                            _impactCooldowns[key] = Time.time + ImpactCooldown;
                            float intensity = Mathf.InverseLerp(MinImpactSpeed, MaxImpactSpeed, closingSpeed);
                            LoveKinematicBridge.RaiseImpact(src, pair.SourceZone, tgt, pair.TargetZone, intensity);
                        }
                    }
                }
            }
        }

        private static float GetZoneSurfaceRadius(string zone)
        {
            switch (zone)
            {
                case "Pelvis": return PelvisSurfaceRadius;
                case "Thighs": return ThighSurfaceRadius;
                default: return 0f;
            }
        }

        private static Vector3? ResolveZonePos(CharacterRigCache r, string zone, Vector3? refPos)
        {
            switch (zone)
            {
                case "Mouth":
                    return r.TongueTip != null ? (Vector3?)r.TongueTip.position : null;

                case "Hands":
                    return PickNearest(
                        r.LeftHand != null ? (Vector3?)r.LeftHand.position : null,
                        r.RightHand != null ? (Vector3?)r.RightHand.position : null,
                        refPos);

                case "Feet":
                    return PickNearest(
                        r.LeftFoot != null ? (Vector3?)r.LeftFoot.position : null,
                        r.RightFoot != null ? (Vector3?)r.RightFoot.position : null,
                        refPos);

                case "Pectorals":
                    Vector3 fwd = r.Pelvis != null ? r.Pelvis.forward : Vector3.forward;
                    Vector3 up = r.Pelvis != null ? r.Pelvis.up : Vector3.up;
                    Vector3 breastOffset = fwd * 0.07f - up * 0.02f;
                    return PickNearest(
                        r.LeftPectoral != null ? (Vector3?)(r.LeftPectoral.position + breastOffset) : null,
                        r.RightPectoral != null ? (Vector3?)(r.RightPectoral.position + breastOffset) : null,
                        refPos);

                case "Thighs":
                    return GetNearestThighPoint(r, refPos);

                case "Vagina":
                    return r.Vagina != null ? (Vector3?)r.Vagina.position : null;

                case "Clitoris":
                    return r.Clitoris != null ? (Vector3?)r.Clitoris.position : null;

                case "Pelvis":
                    if (r.Pelvis == null) return null;
                    return (Vector3?)(r.Pelvis.position - r.Pelvis.forward * PelvisBackOffset);

                default:
                    return null;
            }
        }

        private static Vector3? GetNearestThighPoint(CharacterRigCache r, Vector3? refPos)
        {
            Vector3? l = ClosestPointOnSegment(r.LeftThighBend, r.LeftShin, refPos);
            Vector3? re = ClosestPointOnSegment(r.RightThighBend, r.RightShin, refPos);
            return PickNearest(l, re, refPos);
        }

        private static Vector3? ClosestPointOnSegment(Transform a, Transform b, Vector3? p)
        {
            if (a == null || b == null) return null;
            if (!p.HasValue) return (a.position + b.position) * 0.5f;

            Vector3 ab = b.position - a.position;
            float sqrLen = ab.sqrMagnitude;
            if (sqrLen < 1e-6f) return a.position;

            float t = Mathf.Clamp01(Vector3.Dot(p.Value - a.position, ab) / sqrLen);
            return a.position + ab * t;
        }

        private static CharacterRigCache GetOrBuildRig(CharacterCustomization cc)
        {
            if (_rigCache.TryGetValue(cc, out var cached) && cached.Pelvis != null)
                return cached;

            var rig = new CharacterRigCache();
            Transform liveHip = null;

            if (cc.bonesNeedSave != null)
            {
                foreach (Transform t in cc.bonesNeedSave)
                {
                    if (t == null) continue;
                    string n = t.name;
                    if (n.EndsWith("hip")) liveHip = t;
                    else if (n.EndsWith("tongue03")) rig.TongueTip = t;
                    else if (n.EndsWith("lMid2")) rig.LeftHand = t;
                    else if (n.EndsWith("rMid2")) rig.RightHand = t;
                    else if (n.EndsWith("lToe")) rig.LeftFoot = t;
                    else if (n.EndsWith("rToe")) rig.RightFoot = t;
                    else if (n.EndsWith("pelvis")) rig.Pelvis = t;
                    else if (n.EndsWith("lPectoral")) rig.LeftPectoral = t;
                    else if (n.EndsWith("rPectoral")) rig.RightPectoral = t;
                    else if (n.EndsWith("lThighBend")) rig.LeftThighBend = t;
                    else if (n.EndsWith("lShin")) rig.LeftShin = t;
                    else if (n.EndsWith("rThighBend")) rig.RightThighBend = t;
                    else if (n.EndsWith("rShin")) rig.RightShin = t;
                }
            }
            Transform searchRoot = liveHip != null ? liveHip : (cc.transform.childCount > 0 ? cc.transform.GetChild(0) : cc.transform);
            foreach (Transform t in searchRoot.GetComponentsInChildren(typeof(Transform), true))
            {
                if (t == null) continue;
                string n = t.name;
                if (rig.TongueTip == null && n.EndsWith("tongue03")) rig.TongueTip = t;
                else if (rig.Vagina == null && n.EndsWith("Vagina")) rig.Vagina = t;
                else if (rig.Clitoris == null && n.EndsWith("Clitoris")) rig.Clitoris = t;
                else if (rig.Pelvis == null && n.EndsWith("pelvis")) rig.Pelvis = t;
                else if (rig.LeftHand == null && n.EndsWith("lMid2")) rig.LeftHand = t;
                else if (rig.RightHand == null && n.EndsWith("rMid2")) rig.RightHand = t;
                else if (rig.LeftPectoral == null && n.EndsWith("lPectoral")) rig.LeftPectoral = t;
                else if (rig.RightPectoral == null && n.EndsWith("rPectoral")) rig.RightPectoral = t;
            }
            _rigCache[cc] = rig;
            return rig;
        }
        private static Vector3? PickNearest(Vector3? a, Vector3? b, Vector3? refPos)
        {
            if (!a.HasValue) return b;
            if (!b.HasValue || !refPos.HasValue) return a;
            return Vector3.SqrMagnitude(a.Value - refPos.Value) <= Vector3.SqrMagnitude(b.Value - refPos.Value) ? a : b;
        }
    }
}