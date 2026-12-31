using FurnitureAnimationsMod;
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

        // source, sourceZone, target, targetZone, exactSubZone, intensity (0..1), impactVelocity
        public static event Action<CharacterCustomization, string, CharacterCustomization, string, string, float, Vector3> OnDetailedImpactSample;
        public static event DetailedProximitySampleHandler OnDetailedProximitySample;

        private static readonly HashSet<int> _furnitureLockedActors = new HashSet<int>();
        private static readonly HashSet<CharacterCustomization> _furnitureActors = new HashSet<CharacterCustomization>();
        private static readonly Dictionary<CharacterCustomization, int> _standaloneTrackCounts =
            new Dictionary<CharacterCustomization, int>();

        public static void SetFurnitureLock(CharacterCustomization actor, bool locked)
        {
            if (actor == null) return;
            int id = actor.GetInstanceID();
            if (locked)
            {
                _furnitureLockedActors.Add(id);
                _furnitureActors.Add(actor);
            }
            else
            {
                _furnitureLockedActors.Remove(id);
                _furnitureActors.Remove(actor);
            }
        }

        public static bool IsFurnitureLocked(CharacterCustomization actor)
        {
            return actor != null && _furnitureLockedActors.Contains(actor.GetInstanceID());
        }

        public static void SetStandaloneTracking(CharacterCustomization actor, bool active)
        {
            if (actor == null) return;

            if (active)
            {
                if (_standaloneTrackCounts.TryGetValue(actor, out int count))
                    _standaloneTrackCounts[actor] = count + 1;
                else
                    _standaloneTrackCounts[actor] = 1;
            }
            else
            {
                if (_standaloneTrackCounts.TryGetValue(actor, out int count))
                {
                    if (count <= 1)
                        _standaloneTrackCounts.Remove(actor);
                    else
                        _standaloneTrackCounts[actor] = count - 1;
                }
            }
        }

        internal static void FillStandaloneActors(List<CharacterCustomization> buffer)
        {
            if (buffer == null || _standaloneTrackCounts.Count == 0) return;

            List<CharacterCustomization> deadKeys = null;
            foreach (var kvp in _standaloneTrackCounts)
            {
                var actor = kvp.Key;
                if (actor == null || !actor.gameObject.activeInHierarchy)
                {
                    if (deadKeys == null) deadKeys = new List<CharacterCustomization>();
                    deadKeys.Add(actor);
                    continue;
                }

                if (!buffer.Contains(actor))
                    buffer.Add(actor);
            }

            if (deadKeys != null)
            {
                for (int i = 0; i < deadKeys.Count; i++)
                    _standaloneTrackCounts.Remove(deadKeys[i]);
            }
        }

        internal static void AppendNearbyFurnitureActors(List<CharacterCustomization> buffer, float maxDistance = 2.5f)
        {
            if (buffer == null || buffer.Count == 0 || _furnitureActors.Count == 0) return;

            float maxDistSqr = maxDistance * maxDistance;
            int initialCount = buffer.Count;
            List<CharacterCustomization> deadActors = null;

            foreach (var furnActor in _furnitureActors)
            {
                if (furnActor == null || !furnActor.gameObject.activeInHierarchy)
                {
                    if (deadActors == null) deadActors = new List<CharacterCustomization>();
                    deadActors.Add(furnActor);
                    continue;
                }

                if (buffer.Contains(furnActor)) continue;

                Vector3 furnPos = furnActor.transform.position;
                for (int i = 0; i < initialCount; i++)
                {
                    var freeActor = buffer[i];
                    if (freeActor != null && (freeActor.transform.position - furnPos).sqrMagnitude <= maxDistSqr)
                    {
                        buffer.Add(furnActor);
                        break;
                    }
                }
            }

            if (deadActors != null)
            {
                for (int i = 0; i < deadActors.Count; i++)
                {
                    if (deadActors[i] != null) _furnitureLockedActors.Remove(deadActors[i].GetInstanceID());
                    _furnitureActors.Remove(deadActors[i]);
                }
            }
        }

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

        internal static void RaiseDetailedImpact(
            CharacterCustomization source, string sourceZone,
            CharacterCustomization target, string targetZone,
            string exactSubZone, float intensity, Vector3 impactVelocity)
        {
            int subCount = OnDetailedImpactSample != null ? OnDetailedImpactSample.GetInvocationList().Length : 0;
            if (Plugin.EnableDebugRadar != null && Plugin.EnableDebugRadar.Value)
            {
                Plugin.Log?.LogInfo($"[ImpactDiag] RaiseDetailedImpact -> {target?.characterName}.{exactSubZone} (subscribers={subCount})");
            }
            OnDetailedImpactSample?.Invoke(source, sourceZone, target, targetZone, exactSubZone, intensity, impactVelocity);
        }

        public delegate void DetailedProximitySampleHandler(
            CharacterCustomization source,
            string sourceZone,
            CharacterCustomization target,
            string targetZone,
            string exactSubZone,
            float distance,
            float maxContactRadius,
            Vector3 worldRelativeVelocity
        );

        internal static void RaiseDetailedProximity(
            CharacterCustomization source, string sourceZone,
            CharacterCustomization target, string targetZone,
            string exactSubZone, float distance, float maxContactRadius,
            Vector3 worldRelativeVelocity)
        {
            OnDetailedProximitySample?.Invoke(
                source, sourceZone, target, targetZone,
                exactSubZone, distance, maxContactRadius, worldRelativeVelocity
            );
        }

        public static string GetTrackingDebugStatus(CharacterCustomization actor)
        {
            if (actor == null) return "Off";

            bool isFurn = IsFurnitureLocked(actor) || actor.interactingObject != null;
            bool isStandalone = _standaloneTrackCounts.TryGetValue(actor, out int count) && count > 0;
            bool isFreePose = Global.code != null &&
                              Global.code.uiFreePose != null &&
                              Global.code.uiFreePose.gameObject.activeInHierarchy &&
                              LoveKinematicTracker._freePoseBuffer.Contains(actor);

            if (!isFurn && !isStandalone && !isFreePose)
                return "Off";

            if (isStandalone && isFurn) return $"ON (Furn+Anim:{count})";
            if (isStandalone) return $"ON (Anim:{count})";
            if (isFurn) return "ON (Furniture)";
            return "ON (FreePose)";
        }

    }

    public static class LoveKinematicTracker
    {
        internal class CharacterRigCache
        {
            public Transform TongueTip; // tongue03
            public Transform LeftHand, RightHand;
            public Transform LeftFoot, RightFoot;
            public Transform Vagina, Clitoris, Pelvis;
            public Transform LeftPectoral, RightPectoral;
            public Transform LeftThighBend, LeftShin, RightThighBend, RightShin;
        }

        internal static readonly Dictionary<CharacterCustomization, CharacterRigCache> _rigCache =
            new Dictionary<CharacterCustomization, CharacterRigCache>();

        private static readonly Dictionary<string, Vector3> _prevRelVectors =
            new Dictionary<string, Vector3>();

        internal static readonly List<CharacterCustomization> _freePoseBuffer =
            new List<CharacterCustomization>();

        // Смещения и радиусы объёмных зон для приведения дистанции к поверхности кожи
        internal const float PelvisSideOffset = 0.05f;  // 8 см влево/вправо от центра таза
        internal const float PelvisBackOffset = 0.06f;  // 7 см назад в область ягодиц
        internal const float PelvisDownOffset = 0.13f;  // 8 см вниз от кости pelvis
        internal const float PelvisSurfaceRadius = 0.10f; // Радиус полусферы (~19 см диаметр)
        internal const float ThighSurfaceRadius = 0.07f;  // Средний радиус мягких тканей бедра
        internal const float PectoralForwardOffset = 0.15f;
        internal const float PectoralSurfaceRadius = 0.075f;
        internal const float MaxScanDistance = 0.20f;   // Синие сферы

        private static float _nextFurnitureSampleTime;
        private static float _nextFreePoseSampleTime;
        private const float SampleInterval = 0.05f; // 20 Гц

        private static readonly Dictionary<string, float> _impactCooldowns = new Dictionary<string, float>();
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
            if (Global.code == null) return;

            bool isFreePoseOpen = Global.code.uiFreePose != null && Global.code.uiFreePose.gameObject.activeInHierarchy;

            if (Time.time < _nextFreePoseSampleTime) return;
            float dt = Mathf.Max(0.01f, Time.time - (_nextFreePoseSampleTime - SampleInterval));
            _nextFreePoseSampleTime = Time.time + SampleInterval;

            _freePoseBuffer.Clear();

            // 1. Участники из открытого редактора Free Pose
            if (isFreePoseOpen)
            {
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
            }

            // 2. Участники, зарегистрированные из LivingCompanions (Carry, поцелуи, позы и анимации)
            LoveKinematicBridge.FillStandaloneActors(_freePoseBuffer);

            // 3. Ближайшие актёры, сидящие/лежащие на мебели (если с ними взаимодействуют в Free Pose или Carry)
            LoveKinematicBridge.AppendNearbyFurnitureActors(_freePoseBuffer, 2.5f);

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

                if (pair.SourceZone == "Hands")
                {
                    EvaluateSingleLimb(src, "LeftHand", srcRig.LeftHand, tgt, tgtRig, pair.TargetZone, dt);
                    EvaluateSingleLimb(src, "RightHand", srcRig.RightHand, tgt, tgtRig, pair.TargetZone, dt);
                }
                else
                {
                    Vector3? prelimTgt = ResolveZonePos(tgtRig, pair.TargetZone, null);
                    Vector3? srcPos = ResolveZonePos(srcRig, pair.SourceZone, prelimTgt);
                    EvaluateSinglePoint(src, pair.SourceZone, pair.SourceZone, srcPos, tgt, tgtRig, pair.TargetZone, dt);
                }
            }
        }

        private static void EvaluateSingleLimb(
            CharacterCustomization src,
            string limbId, Transform limbTransform,
            CharacterCustomization tgt, CharacterRigCache tgtRig,
            string targetZone, float dt)
        {
            if (limbTransform == null) return;
            EvaluateSinglePoint(src, "Hands", limbId, limbTransform.position, tgt, tgtRig, targetZone, dt);
        }

        private static void EvaluateSinglePoint(
            CharacterCustomization src, string logicalSourceZone, string uniqueSourceId, Vector3? srcPos,
            CharacterCustomization tgt, CharacterRigCache tgtRig,
            string targetZone, float dt)
        {
            if (!srcPos.HasValue) return;

            if (targetZone == "Pelvis")
            {
                if (tgtRig.Pelvis != null)
                {
                    Vector3 fwd = tgtRig.Pelvis.forward;
                    Vector3 right = tgtRig.Pelvis.right;
                    Vector3 up = tgtRig.Pelvis.up;

                    Vector3 baseBack = tgtRig.Pelvis.position - fwd * PelvisBackOffset - up * PelvisDownOffset;
                    Vector3 lPelvis = baseBack - right * PelvisSideOffset;
                    Vector3 rPelvis = baseBack + right * PelvisSideOffset;

                    bool isLeft = (srcPos.Value - lPelvis).sqrMagnitude <= (srcPos.Value - rPelvis).sqrMagnitude;
                    Vector3 nearestPelvis = isLeft ? lPelvis : rPelvis;
                    string subZoneId = isLeft ? "LeftPelvis" : "RightPelvis";

                    EvaluateConcreteTarget(src, logicalSourceZone, uniqueSourceId, srcPos.Value, tgt, tgtRig, "Pelvis", subZoneId, nearestPelvis, dt);
                }
                return;
            }

            if (targetZone == "Thighs")
            {
                Vector3? lThigh = ClosestPointOnCylinderSegment(tgtRig.LeftThighBend, tgtRig.LeftShin, srcPos.Value);
                Vector3? rThigh = ClosestPointOnCylinderSegment(tgtRig.RightThighBend, tgtRig.RightShin, srcPos.Value);
                EvaluateConcreteTarget(src, logicalSourceZone, uniqueSourceId, srcPos.Value, tgt, tgtRig, "Thighs", "LeftThigh", lThigh, dt);
                EvaluateConcreteTarget(src, logicalSourceZone, uniqueSourceId, srcPos.Value, tgt, tgtRig, "Thighs", "RightThigh", rThigh, dt);
                return;
            }

            if (targetZone == "Pectorals")
            {
                Vector3 fwd = tgtRig.Pelvis != null ? tgtRig.Pelvis.forward : Vector3.forward;
                Vector3 up = tgtRig.Pelvis != null ? tgtRig.Pelvis.up : Vector3.up;
                Vector3 offset = fwd * 0.07f - up * 0.02f;
                Vector3? lPec = tgtRig.LeftPectoral != null ? (Vector3?)(tgtRig.LeftPectoral.position + offset) : null;
                Vector3? rPec = tgtRig.RightPectoral != null ? (Vector3?)(tgtRig.RightPectoral.position + offset) : null;
                EvaluateConcreteTarget(src, logicalSourceZone, uniqueSourceId, srcPos.Value, tgt, tgtRig, "Pectorals", "LeftPectoral", lPec, dt);
                EvaluateConcreteTarget(src, logicalSourceZone, uniqueSourceId, srcPos.Value, tgt, tgtRig, "Pectorals", "RightPectoral", rPec, dt);
                return;
            }
            Vector3? tgtPos = ResolveZonePos(tgtRig, targetZone, srcPos);
            EvaluateConcreteTarget(src, logicalSourceZone, uniqueSourceId, srcPos.Value, tgt, tgtRig, targetZone, targetZone, tgtPos, dt);
        }

        private static void EvaluateConcreteTarget(
            CharacterCustomization src, string logicalSourceZone, string uniqueSourceId, Vector3 srcPos,
            CharacterCustomization tgt, CharacterRigCache tgtRig,
            string logicalTargetZone, string uniqueTargetId, Vector3? tgtPos,
            float dt)
        {
            if (!tgtPos.HasValue) return;
            Vector3 relVec = srcPos - tgtPos.Value;

            // Для груди отсекаем ложные срабатывания со стороны спины
            if (logicalTargetZone == "Pectorals")
            {
                Transform pec = tgtRig.LeftPectoral != null ? tgtRig.LeftPectoral : tgtRig.RightPectoral;
                Vector3 chestForward = pec != null ? pec.forward : Vector3.forward;
                if (Vector3.Dot(relVec, chestForward) < -0.02f) return;
            }

            string key = $"{src.GetInstanceID()}_{uniqueSourceId}_{tgt.GetInstanceID()}_{uniqueTargetId}";

            // Переводим относительный вектор в локальную систему координат корпуса цели,
            // чтобы совместная ходьба, бег и повороты пары не давали ложную скорость трения и фантомные удары!
            Transform refFrame = tgtRig.Pelvis != null ? tgtRig.Pelvis : tgt.transform;
            Vector3 localRel = refFrame.InverseTransformVector(relVec);

            bool hasPrev = _prevRelVectors.TryGetValue(key, out Vector3 prevLocalRel);
            _prevRelVectors[key] = localRel;

            float surfaceRadius = GetZoneSurfaceRadius(logicalTargetZone);
            float dist = Mathf.Max(0f, localRel.magnitude - surfaceRadius);
            float prevDist = hasPrev ? Mathf.Max(0f, prevLocalRel.magnitude - surfaceRadius) : dist;

            if (dist <= MaxScanDistance || prevDist <= MaxScanDistance)
            {
                float relativeSpeed = hasPrev ? Vector3.Distance(localRel, prevLocalRel) / dt : 0f;
                LoveKinematicBridge.RaiseSample(src, uniqueSourceId, tgt, uniqueTargetId, dist, relativeSpeed);
            }

            float maxContactRadius = GetPainContactRadius(logicalTargetZone);
            if (dist <= maxContactRadius)
            {
                Vector3 localVel = hasPrev ? (localRel - prevLocalRel) / dt : Vector3.zero;
                Vector3 worldRelVel = refFrame.TransformVector(localVel);
                LoveKinematicBridge.RaiseDetailedProximity(
                    src, uniqueSourceId, tgt, logicalTargetZone,
                    uniqueTargetId, dist, maxContactRadius, worldRelVel
                );
            }

            // Проверка болевого импульса (шлепок или пощёчина)
            if (hasPrev && logicalSourceZone == "Hands" &&
                (logicalTargetZone == "Pectorals" || logicalTargetZone == "Thighs" || logicalTargetZone == "Pelvis" || logicalTargetZone == "Mouth"))
            {
                float contactRadius = GetPainContactRadius(logicalTargetZone);
                float closingSpeed = (prevDist - dist) / dt;
                if (dist <= contactRadius && closingSpeed >= MinImpactSpeed && closingSpeed <= 8.0f)
                {
                    if (!_impactCooldowns.TryGetValue(key, out float nextAllowed) || Time.time >= nextAllowed)
                    {
                        _impactCooldowns[key] = Time.time + ImpactCooldown;
                        float intensity = Mathf.InverseLerp(MinImpactSpeed, MaxImpactSpeed, closingSpeed);

                        if (Plugin.EnableDebugRadar != null && Plugin.EnableDebugRadar.Value)
                        {
                            Plugin.Log?.LogInfo(
                                $"[ImpactDiag] frame={Time.frameCount} | " +
                                $"{src.characterName}.{uniqueSourceId} -> {tgt.characterName}.{uniqueTargetId} | " +
                                $"dist={dist:F3} prevDist={prevDist:F3} closing={closingSpeed:F2}m/s intensity={intensity:F2}"
                            );
                        }

                        LoveKinematicBridge.RaiseImpact(src, uniqueSourceId, tgt, logicalTargetZone, intensity);

                        Vector3 localVel = (localRel - prevLocalRel) / dt;
                        Vector3 impactVelocity = refFrame.TransformVector(localVel);
                        LoveKinematicBridge.RaiseDetailedImpact(src, uniqueSourceId, tgt, logicalTargetZone, uniqueTargetId, intensity, impactVelocity);
                    }
                }
            }
        }

        internal static float GetPainContactRadius(string zone)
        {
            switch (zone)
            {
                case "Pectorals": return 0.10f;
                case "Thighs": return 0.10f;
                case "Pelvis": return 0.10f;
                case "Mouth": return 0.10f;
                default: return 0.10f;
            }
        }
        internal static float GetZoneSurfaceRadius(string zone)
        {
            switch (zone)
            {
                case "Pelvis": return PelvisSurfaceRadius;
                case "Thighs": return ThighSurfaceRadius;
                case "Pectorals": return PectoralSurfaceRadius;
                default: return 0f;
            }
        }
        internal static Vector3? ResolveZonePos(CharacterRigCache r, string zone, Vector3? refPos)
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
                    if (r.LeftPectoral != null && r.RightPectoral != null)
                    {
                        Vector3 lPos = r.LeftPectoral.position + r.LeftPectoral.forward * PectoralForwardOffset;
                        Vector3 rPos = r.RightPectoral.position + r.RightPectoral.forward * PectoralForwardOffset;
                        if (!refPos.HasValue) return (lPos + rPos) * 0.5f;
                        return Vector3.Distance(refPos.Value, lPos) < Vector3.Distance(refPos.Value, rPos) ? lPos : rPos;
                    }
                    if (r.LeftPectoral != null)
                        return r.LeftPectoral.position + r.LeftPectoral.forward * PectoralForwardOffset;
                    if (r.RightPectoral != null)
                        return r.RightPectoral.position + r.RightPectoral.forward * PectoralForwardOffset;
                    return null;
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
            Vector3? l = ClosestPointOnCylinderSegment(r.LeftThighBend, r.LeftShin, refPos);
            Vector3? re = ClosestPointOnCylinderSegment(r.RightThighBend, r.RightShin, refPos);
            return PickNearest(l, re, refPos);
        }

        private static Vector3? ClosestPointOnCylinderSegment(Transform thighBend, Transform shin, Vector3? refPos)
        {
            if (thighBend == null || shin == null || !refPos.HasValue) return null;

            // Ось цилиндра бедра: от отступа ниже тазобедренного сустава до колена
            Vector3 a = Vector3.Lerp(thighBend.position, shin.position, 0.25f);
            Vector3 b = Vector3.Lerp(thighBend.position, shin.position, 0.92f);

            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.0001f) return null;

            float t = Vector3.Dot(refPos.Value - a, ab) / lenSq;

            // Строго отсекаем всё, что выше верхнего торца или ниже нижнего торца (без полусфер!)
            if (t < 0f || t > 1f) return null;

            return a + ab * t;
        }

        internal static CharacterRigCache GetOrBuildRig(CharacterCustomization cc)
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

    [DefaultExecutionOrder(25000)]
    public class LateKinematicRunner : MonoBehaviour
    {
        private void LateUpdate()
        {
            LoveKinematicTracker.TickFreePose();
        }
    }

}
