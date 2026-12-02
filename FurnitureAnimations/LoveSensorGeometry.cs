using System.Collections.Generic;
using UnityEngine;
using FurnitureAnimationsMod;

namespace FurnitureAnimations
{
    public class LoveSensorGeometry : MonoBehaviour
    {
        private struct GizmoSphere
        {
            public Vector3 Center;
            public float Radius;
            public bool IsYellow;
        }

        private struct GizmoCapsule
        {
            public Vector3 Start;
            public Vector3 End;
            public float Radius;
            public bool IsYellow;
        }

        private struct GizmoLine
        {
            public Vector3 Start;
            public Vector3 End;
        }

        private Material _lineMaterial;
        private readonly List<GizmoSphere> _spheres = new List<GizmoSphere>(64);
        private readonly List<GizmoCapsule> _capsules = new List<GizmoCapsule>(16);
        private readonly List<GizmoLine> _lines = new List<GizmoLine>(32);
        private readonly HashSet<CharacterCustomization> _activeActors = new HashSet<CharacterCustomization>();

        private static readonly Color GreenColor = new Color(0.15f, 0.95f, 0.30f, 0.90f);
        private static readonly Color YellowColor = new Color(1.00f, 0.88f, 0.15f, 0.85f);

        private void OnEnable()
        {
            Camera.onPostRender += DrawForCamera;
        }

        private void OnDisable()
        {
            Camera.onPostRender -= DrawForCamera;
        }

        private static bool _loggedOnce;

        private void EnsureMaterial()
        {
            if (_lineMaterial != null) return;
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            if (shader == null)
            {
                if (!_loggedOnce)
                {
                    _loggedOnce = true;
                    Plugin.Log?.LogWarning("[LoveSensorGeometry] Не найден подходящий шейдер для отрисовки линий!");
                }
                return;
            }

            _lineMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            _lineMaterial.SetInt("_SrcBlend", 5);  // SrcAlpha
            _lineMaterial.SetInt("_DstBlend", 10); // OneMinusSrcAlpha
            _lineMaterial.SetInt("_Cull", 0);      // Off
            _lineMaterial.SetInt("_ZWrite", 0);
            _lineMaterial.SetInt("_ZTest", 8);     // Always
        }

        private void DrawForCamera(Camera cam)
        {
            if (Plugin.EnableDebugRadar == null || !Plugin.EnableDebugRadar.Value) return;
            // Пропускаем ортографические UI-камеры, рисуем для всех перспективных 3D-камер (включая камеры мебели и FreePose)
            if (cam == null || cam.orthographic || cam.clearFlags == CameraClearFlags.Nothing) return;

            CollectGeometry();
            if (!_loggedOnce)
            {
                _loggedOnce = true;
                Plugin.Log?.LogInfo($"[LoveSensorGeometry] Active draw: cam={cam.name} (tag={cam.tag}), actors={_activeActors.Count}, spheres={_spheres.Count}, capsules={_capsules.Count}");
            }

            if (_spheres.Count == 0 && _capsules.Count == 0 && _lines.Count == 0) return;

            EnsureMaterial();
            if (_lineMaterial == null) return;
            _lineMaterial.SetPass(0);

            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;
            GL.Begin(GL.LINES);

            for (int i = 0; i < _spheres.Count; i++)
            {
                var s = _spheres[i];
                GL.Color(s.IsYellow ? YellowColor : GreenColor);
                DrawWireSphere(s.Center, s.Radius, 24);
            }

            for (int i = 0; i < _capsules.Count; i++)
            {
                var c = _capsules[i];
                GL.Color(c.IsYellow ? YellowColor : GreenColor);
                DrawWireCapsule(c.Start, c.End, c.Radius, 24);
            }

            GL.Color(YellowColor);
            for (int i = 0; i < _lines.Count; i++)
            {
                GL.Vertex(_lines[i].Start);
                GL.Vertex(_lines[i].End);
            }

            GL.End();
            GL.PopMatrix();
        }


        private void CollectGeometry()
        {
            _spheres.Clear();
            _capsules.Clear();
            _lines.Clear();
            _activeActors.Clear();

            // 1. Персонажи из FreePose
            if (Global.code != null && Global.code.uiFreePose != null && Global.code.uiFreePose.gameObject.activeInHierarchy)
            {
                for (int i = 0; i < LoveKinematicTracker._freePoseBuffer.Count; i++)
                {
                    var cc = LoveKinematicTracker._freePoseBuffer[i];
                    if (cc != null) _activeActors.Add(cc);
                }
            }

            // 2. Персонажи, зафиксированные на мебели
            foreach (var cc in LoveKinematicTracker._rigCache.Keys)
            {
                if (cc != null && cc.gameObject.activeInHierarchy &&
                    (LoveKinematicBridge.IsFurnitureLocked(cc) || cc.interactingObject != null))
                {
                    _activeActors.Add(cc);
                }
            }

            foreach (var cc in _activeActors)
            {
                var r = LoveKinematicTracker.GetOrBuildRig(cc);
                if (r == null) continue;

                // --- ЗЕЛЁНЫЕ ЗОНЫ ПРИЁМА + ЖЁЛТЫЕ КОНТУРЫ КОНТАКТА ---
                if (r.Pelvis != null)
                {
                    Vector3 fwd = r.Pelvis.forward;
                    Vector3 right = r.Pelvis.right;
                    Vector3 up = r.Pelvis.up;
                    Vector3 baseBack = r.Pelvis.position - fwd * LoveKinematicTracker.PelvisBackOffset - up * LoveKinematicTracker.PelvisDownOffset;
                    Vector3 lPelvis = baseBack - right * LoveKinematicTracker.PelvisSideOffset;
                    Vector3 rPelvis = baseBack + right * LoveKinematicTracker.PelvisSideOffset;

                    float surfR = LoveKinematicTracker.PelvisSurfaceRadius;
                    float painR = surfR + LoveKinematicTracker.GetPainContactRadius("Pelvis");

                    _spheres.Add(new GizmoSphere { Center = lPelvis, Radius = surfR, IsYellow = false });
                    _spheres.Add(new GizmoSphere { Center = rPelvis, Radius = surfR, IsYellow = false });
                    _spheres.Add(new GizmoSphere { Center = lPelvis, Radius = painR, IsYellow = true });
                    _spheres.Add(new GizmoSphere { Center = rPelvis, Radius = painR, IsYellow = true });
                }

                AddThighGizmos(r.LeftThighBend, r.LeftShin);
                AddThighGizmos(r.RightThighBend, r.RightShin);

                if (r.LeftPectoral != null || r.RightPectoral != null)
                {
                    Vector3 fwd = r.Pelvis != null ? r.Pelvis.forward : Vector3.forward;
                    Vector3 up = r.Pelvis != null ? r.Pelvis.up : Vector3.up;
                    Vector3 offset = fwd * 0.07f - up * 0.02f;
                    float surfR = LoveKinematicTracker.GetZoneSurfaceRadius("Pectorals");
                    float painR = surfR + LoveKinematicTracker.GetPainContactRadius("Pectorals");

                    if (r.LeftPectoral != null)
                    {
                        Vector3 p = r.LeftPectoral.position + offset;
                        _spheres.Add(new GizmoSphere { Center = p, Radius = surfR, IsYellow = false });
                        _spheres.Add(new GizmoSphere { Center = p, Radius = painR, IsYellow = true });
                    }
                    if (r.RightPectoral != null)
                    {
                        Vector3 p = r.RightPectoral.position + offset;
                        _spheres.Add(new GizmoSphere { Center = p, Radius = surfR, IsYellow = false });
                        _spheres.Add(new GizmoSphere { Center = p, Radius = painR, IsYellow = true });
                    }
                }

                if (r.TongueTip != null)
                {
                    float surfR = LoveKinematicTracker.GetZoneSurfaceRadius("Mouth");
                    float painR = surfR + LoveKinematicTracker.GetPainContactRadius("Mouth");
                    _spheres.Add(new GizmoSphere { Center = r.TongueTip.position, Radius = surfR, IsYellow = false });
                    _spheres.Add(new GizmoSphere { Center = r.TongueTip.position, Radius = painR, IsYellow = true });
                }
                if (r.Vagina != null)
                    _spheres.Add(new GizmoSphere { Center = r.Vagina.position, Radius = LoveKinematicTracker.GetZoneSurfaceRadius("Vagina"), IsYellow = false });
                if (r.Clitoris != null)
                    _spheres.Add(new GizmoSphere { Center = r.Clitoris.position, Radius = LoveKinematicTracker.GetZoneSurfaceRadius("Clitoris"), IsYellow = false });

                // --- ЖЁЛТЫЕ АКТИВНЫЕ ДАТЧИКИ (кисти и стопы) ---
                if (r.LeftHand != null)
                    _spheres.Add(new GizmoSphere { Center = r.LeftHand.position, Radius = 0.03f, IsYellow = true });
                if (r.RightHand != null)
                    _spheres.Add(new GizmoSphere { Center = r.RightHand.position, Radius = 0.03f, IsYellow = true });
                if (r.LeftFoot != null)
                    _spheres.Add(new GizmoSphere { Center = r.LeftFoot.position, Radius = 0.035f, IsYellow = true });
                if (r.RightFoot != null)
                    _spheres.Add(new GizmoSphere { Center = r.RightFoot.position, Radius = 0.035f, IsYellow = true });
            }

            // --- ЖЁЛТЫЕ ЛИНИИ СБЛИЖЕНИЯ ---
            foreach (var src in _activeActors)
            {
                var srcRig = LoveKinematicTracker.GetOrBuildRig(src);
                foreach (var tgt in _activeActors)
                {
                    if (src == tgt) continue;
                    var tgtRig = LoveKinematicTracker.GetOrBuildRig(tgt);

                    for (int k = 0; k < LoveSensorCatalog.ActivePairs.Count; k++)
                    {
                        var pair = LoveSensorCatalog.ActivePairs[k];
                        if (pair.SourceZone == "Hands")
                        {
                            TryAddProximityLine(srcRig.LeftHand, tgtRig, pair.TargetZone);
                            TryAddProximityLine(srcRig.RightHand, tgtRig, pair.TargetZone);
                        }
                        else
                        {
                            Vector3? tgtPos = LoveKinematicTracker.ResolveZonePos(tgtRig, pair.TargetZone, null);
                            Vector3? srcPos = LoveKinematicTracker.ResolveZonePos(srcRig, pair.SourceZone, tgtPos);
                            if (srcPos.HasValue && tgtPos.HasValue)
                            {
                                float dist = Mathf.Max(0f, Vector3.Distance(srcPos.Value, tgtPos.Value) - LoveKinematicTracker.GetZoneSurfaceRadius(pair.TargetZone));
                                if (dist <= LoveKinematicTracker.MaxScanDistance)
                                    _lines.Add(new GizmoLine { Start = srcPos.Value, End = tgtPos.Value });
                            }
                        }
                    }
                }
            }
        }

        private void AddThighGizmos(Transform thighBend, Transform shin)
        {
            if (thighBend == null || shin == null) return;
            Vector3 start = Vector3.Lerp(thighBend.position, shin.position, 0.20f);
            Vector3 end = shin.position;
            float surfR = LoveKinematicTracker.ThighSurfaceRadius;
            float painR = surfR + LoveKinematicTracker.GetPainContactRadius("Thighs");

            _capsules.Add(new GizmoCapsule { Start = start, End = end, Radius = surfR, IsYellow = false });
            _capsules.Add(new GizmoCapsule { Start = start, End = end, Radius = painR, IsYellow = true });
        }
        private void TryAddProximityLine(Transform limb, LoveKinematicTracker.CharacterRigCache tgtRig, string targetZone)
        {
            if (limb == null) return;
            Vector3? tgtPos = LoveKinematicTracker.ResolveZonePos(tgtRig, targetZone, limb.position);
            if (!tgtPos.HasValue) return;
            float dist = Mathf.Max(0f, Vector3.Distance(limb.position, tgtPos.Value) - LoveKinematicTracker.GetZoneSurfaceRadius(targetZone));
            if (dist <= LoveKinematicTracker.MaxScanDistance)
                _lines.Add(new GizmoLine { Start = limb.position, End = tgtPos.Value });
        }
        private static void DrawWireSphere(Vector3 center, float radius, int segments)
        {
            DrawCircle(center, Vector3.right, Vector3.up, radius, segments);
            DrawCircle(center, Vector3.right, Vector3.forward, radius, segments);
            DrawCircle(center, Vector3.up, Vector3.forward, radius, segments);
        }
        private static void DrawWireCapsule(Vector3 a, Vector3 b, float radius, int segments)
        {
            Vector3 axis = b - a;
            if (axis.sqrMagnitude < 1e-6f)
            {
                DrawWireSphere(a, radius, segments);
                return;
            }
            axis.Normalize();
            Vector3 ortho1 = Vector3.Cross(axis, Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 ortho2 = Vector3.Cross(axis, ortho1).normalized;
            DrawCircle(a, ortho1, ortho2, radius, segments);
            DrawCircle(b, ortho1, ortho2, radius, segments);
            DrawCircle(a, ortho1, axis, radius, segments);
            DrawCircle(b, ortho2, axis, radius, segments);
            GL.Vertex(a + ortho1 * radius); GL.Vertex(b + ortho1 * radius);
            GL.Vertex(a - ortho1 * radius); GL.Vertex(b - ortho1 * radius);
            GL.Vertex(a + ortho2 * radius); GL.Vertex(b + ortho2 * radius);
            GL.Vertex(a - ortho2 * radius); GL.Vertex(b - ortho2 * radius);
        }
        private static void DrawCircle(Vector3 center, Vector3 axis1, Vector3 axis2, float radius, int segments)
        {
            float step = Mathf.PI * 2f / segments;
            Vector3 prev = center + axis1 * radius;
            for (int i = 1; i <= segments; i++)
            {
                float angle = step * i;
                Vector3 next = center + (axis1 * Mathf.Cos(angle) + axis2 * Mathf.Sin(angle)) * radius;
                GL.Vertex(prev);
                GL.Vertex(next);
                prev = next;
            }
        }
    }
}
