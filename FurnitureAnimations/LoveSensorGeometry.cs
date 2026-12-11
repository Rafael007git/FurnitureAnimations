using System.Collections.Generic;
using UnityEngine;
using FurnitureAnimationsMod;

namespace FurnitureAnimations
{
    public class LoveSensorGeometry : MonoBehaviour
    {
        private enum GizmoColor { Green, Yellow, Blue }

        private struct GizmoSphere
        {
            public Vector3 Center;
            public float Radius;
            public GizmoColor Color;
            public bool IsHemisphere;
            public Vector3 FrontDir;
        }

        private struct GizmoCapsule
        {
            public Vector3 Start;
            public Vector3 End;
            public float Radius;
            public GizmoColor Color;
            public bool IsCylinder;
        }

        private struct GizmoLine
        {
            public Vector3 Start;
            public Vector3 End;
        }

        private struct ScreenSeg
        {
            public Vector2 A;
            public Vector2 B;
            public Color Color;
        }

        private Material _lineMaterial;
        private bool _shaderChecked;
        private Camera _cachedCam;

        private readonly List<GizmoSphere> _spheres = new List<GizmoSphere>(64);
        private readonly List<GizmoCapsule> _capsules = new List<GizmoCapsule>(16);
        private readonly List<GizmoLine> _lines = new List<GizmoLine>(32);
        private readonly List<ScreenSeg> _screenSegs = new List<ScreenSeg>(2048);
        private readonly HashSet<CharacterCustomization> _activeActors = new HashSet<CharacterCustomization>();

        private static readonly Color GreenColor = new Color(0.15f, 0.95f, 0.30f, 0.90f);
        private static readonly Color YellowColor = new Color(1.00f, 0.88f, 0.15f, 0.85f);
        private static readonly Color BlueColor = new Color(0.25f, 0.65f, 1.00f, 0.28f);

        private static Color ResolveColor(GizmoColor c)
        {
            switch (c)
            {
                case GizmoColor.Yellow: return YellowColor;
                case GizmoColor.Blue: return BlueColor;
                default: return GreenColor;
            }
        }

        private void EnsureMaterial()
        {
            if (_shaderChecked) return;
            _shaderChecked = true;

            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return;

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

        private Camera ResolveActiveCamera()
        {
            if (_cachedCam != null && _cachedCam.isActiveAndEnabled && !_cachedCam.orthographic)
                return _cachedCam;

            if (Camera.main != null && Camera.main.isActiveAndEnabled && !Camera.main.orthographic)
            {
                _cachedCam = Camera.main;
                return _cachedCam;
            }

            foreach (var cam in Camera.allCameras)
            {
                if (cam != null && cam.isActiveAndEnabled && !cam.orthographic && cam.clearFlags != CameraClearFlags.Nothing)
                {
                    _cachedCam = cam;
                    return _cachedCam;
                }
            }

            return null;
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

                // --- ЗЕЛЁНЫЕ ЗОНЫ ПРИЁМА + ЖЁЛТЫЕ КОНТУРЫ УДАРА + СИНИЕ ГРАНИЦЫ ЧУВСТВИТЕЛЬНОСТИ ---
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
                    float scanR = surfR + LoveKinematicTracker.MaxScanDistance;

                    _spheres.Add(new GizmoSphere { Center = lPelvis, Radius = surfR, Color = GizmoColor.Green });
                    _spheres.Add(new GizmoSphere { Center = rPelvis, Radius = surfR, Color = GizmoColor.Green });
                    _spheres.Add(new GizmoSphere { Center = lPelvis, Radius = painR, Color = GizmoColor.Yellow });
                    _spheres.Add(new GizmoSphere { Center = rPelvis, Radius = painR, Color = GizmoColor.Yellow });
                    _spheres.Add(new GizmoSphere { Center = lPelvis, Radius = scanR, Color = GizmoColor.Blue });
                    _spheres.Add(new GizmoSphere { Center = rPelvis, Radius = scanR, Color = GizmoColor.Blue });
                }

                AddThighGizmos(r.LeftThighBend, r.LeftShin);
                AddThighGizmos(r.RightThighBend, r.RightShin);

                if (r.LeftPectoral != null || r.RightPectoral != null)
                {
                    float pecSurfR = LoveKinematicTracker.PectoralSurfaceRadius;
                    float pecPainR = pecSurfR + LoveKinematicTracker.GetPainContactRadius("Pectorals");
                    float pecScanR = pecSurfR + LoveKinematicTracker.MaxScanDistance;

                    if (r.LeftPectoral != null)
                    {
                        Vector3 lPecFwd = r.LeftPectoral.forward;
                        Vector3 p = r.LeftPectoral.position + lPecFwd * LoveKinematicTracker.PectoralForwardOffset;
                        _spheres.Add(new GizmoSphere { Center = p, Radius = pecSurfR, Color = GizmoColor.Green, IsHemisphere = true, FrontDir = lPecFwd });
                        _spheres.Add(new GizmoSphere { Center = p, Radius = pecPainR, Color = GizmoColor.Yellow, IsHemisphere = true, FrontDir = lPecFwd });
                        _spheres.Add(new GizmoSphere { Center = p, Radius = pecScanR, Color = GizmoColor.Blue, IsHemisphere = true, FrontDir = lPecFwd });
                    }
                    if (r.RightPectoral != null)
                    {
                        Vector3 rPecFwd = r.RightPectoral.forward;
                        Vector3 p = r.RightPectoral.position + rPecFwd * LoveKinematicTracker.PectoralForwardOffset;
                        _spheres.Add(new GizmoSphere { Center = p, Radius = pecSurfR, Color = GizmoColor.Green, IsHemisphere = true, FrontDir = rPecFwd });
                        _spheres.Add(new GizmoSphere { Center = p, Radius = pecPainR, Color = GizmoColor.Yellow, IsHemisphere = true, FrontDir = rPecFwd });
                        _spheres.Add(new GizmoSphere { Center = p, Radius = pecScanR, Color = GizmoColor.Blue, IsHemisphere = true, FrontDir = rPecFwd });
                    }
                }

                if (r.TongueTip != null)
                {
                    float surfR = Mathf.Max(0.025f, LoveKinematicTracker.GetZoneSurfaceRadius("Mouth"));
                    float painR = surfR + LoveKinematicTracker.GetPainContactRadius("Mouth");
                    float scanR = surfR + LoveKinematicTracker.MaxScanDistance;
                    _spheres.Add(new GizmoSphere { Center = r.TongueTip.position, Radius = surfR, Color = GizmoColor.Green });
                    _spheres.Add(new GizmoSphere { Center = r.TongueTip.position, Radius = painR, Color = GizmoColor.Yellow });
                    _spheres.Add(new GizmoSphere { Center = r.TongueTip.position, Radius = scanR, Color = GizmoColor.Blue });
                }
                if (r.Vagina != null)
                    _spheres.Add(new GizmoSphere { Center = r.Vagina.position, Radius = LoveKinematicTracker.GetZoneSurfaceRadius("Vagina"), Color = GizmoColor.Green });
                if (r.Clitoris != null)
                    _spheres.Add(new GizmoSphere { Center = r.Clitoris.position, Radius = LoveKinematicTracker.GetZoneSurfaceRadius("Clitoris"), Color = GizmoColor.Green });

                // --- ЖЁЛТЫЕ АКТИВНЫЕ ДАТЧИКИ (кисти и стопы) ---
                if (r.LeftHand != null)
                    _spheres.Add(new GizmoSphere { Center = r.LeftHand.position, Radius = 0.03f, Color = GizmoColor.Yellow });
                if (r.RightHand != null)
                    _spheres.Add(new GizmoSphere { Center = r.RightHand.position, Radius = 0.03f, Color = GizmoColor.Yellow });
                if (r.LeftFoot != null)
                    _spheres.Add(new GizmoSphere { Center = r.LeftFoot.position, Radius = 0.035f, Color = GizmoColor.Yellow });
                if (r.RightFoot != null)
                    _spheres.Add(new GizmoSphere { Center = r.RightFoot.position, Radius = 0.035f, Color = GizmoColor.Yellow });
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
            Vector3 start = Vector3.Lerp(thighBend.position, shin.position, 0.25f);
            Vector3 end = Vector3.Lerp(thighBend.position, shin.position, 0.92f);
            float surfR = LoveKinematicTracker.ThighSurfaceRadius;
            float painR = surfR + LoveKinematicTracker.GetPainContactRadius("Thighs");
            float scanR = surfR + LoveKinematicTracker.MaxScanDistance;

            _capsules.Add(new GizmoCapsule { Start = start, End = end, Radius = surfR, Color = GizmoColor.Green, IsCylinder = true });
            _capsules.Add(new GizmoCapsule { Start = start, End = end, Radius = painR, Color = GizmoColor.Yellow, IsCylinder = true });
            _capsules.Add(new GizmoCapsule { Start = start, End = end, Radius = scanR, Color = GizmoColor.Blue, IsCylinder = true });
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
        private void OnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            if (Plugin.EnableDebugRadar == null || !Plugin.EnableDebugRadar.Value) return;
            Camera cam = ResolveActiveCamera();
            if (cam == null) return;
            CollectGeometry();
            if (_spheres.Count == 0 && _capsules.Count == 0 && _lines.Count == 0) return;
            _screenSegs.Clear();
            for (int i = 0; i < _spheres.Count; i++)
            {
                var s = _spheres[i];
                Color col = ResolveColor(s.Color);
                if (s.IsHemisphere)
                    ProjectWireHemisphere(cam, s.Center, s.FrontDir, s.Radius, 24, col);
                else
                    ProjectWireSphere(cam, s.Center, s.Radius, 24, col);
            }
            for (int i = 0; i < _capsules.Count; i++)
            {
                var c = _capsules[i];
                ProjectWireCapsule(cam, c.Start, c.End, c.Radius, 24, ResolveColor(c.Color), c.IsCylinder);
            }
            for (int i = 0; i < _lines.Count; i++)
            {
                ProjectLine3(cam, _lines[i].Start, _lines[i].End, YellowColor);
            }
            FlushScreenSegments();
        }

        private void ProjectLine3(Camera cam, Vector3 a, Vector3 b, Color color)
        {
            Vector3 sa = cam.WorldToScreenPoint(a);
            Vector3 sb = cam.WorldToScreenPoint(b);
            if (sa.z <= 0.05f || sb.z <= 0.05f) return;
            Vector2 p1 = new Vector2(sa.x, Screen.height - sa.y);
            Vector2 p2 = new Vector2(sb.x, Screen.height - sb.y);
            if ((p2 - p1).sqrMagnitude < 0.25f) return;
            _screenSegs.Add(new ScreenSeg { A = p1, B = p2, Color = color });
        }
        private void ProjectWireSphere(Camera cam, Vector3 center, float radius, int segments, Color color)
        {
            Vector3 toCenter = center - cam.transform.position;
            float dist = toCenter.magnitude;
            if (dist <= radius + 0.01f) return;

            // Точный радиус видимого горизонта сферы в перспективе
            Vector3 normal = toCenter / dist;
            float sinAlpha = radius / dist;
            float cosAlpha = Mathf.Sqrt(Mathf.Max(0.0001f, 1f - sinAlpha * sinAlpha));
            Vector3 horizonCenter = center - normal * (radius * sinAlpha);
            float horizonRadius = radius * cosAlpha;

            Vector3 refUp = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 ortho1 = Vector3.Cross(normal, refUp).normalized;
            Vector3 ortho2 = Vector3.Cross(normal, ortho1).normalized;

            ProjectCircle(cam, horizonCenter, ortho1, ortho2, horizonRadius, segments, color);
        }

        private void ProjectWireHemisphere(Camera cam, Vector3 center, Vector3 frontDir, float radius, int segments, Color color)
        {
            Vector3 toCenter = center - cam.transform.position;
            float dist = toCenter.magnitude;
            if (dist <= radius + 0.01f) return;

            Vector3 viewNormal = toCenter / dist;
            Vector3 f = frontDir.normalized;

            // 1. Экваториальное основание полусферы (круг на грудной клетке, перпендикулярный frontDir)
            Vector3 refUp = Mathf.Abs(Vector3.Dot(f, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 eq1 = Vector3.Cross(f, refUp).normalized;
            Vector3 eq2 = Vector3.Cross(f, eq1).normalized;
            ProjectCircle(cam, center, eq1, eq2, radius, segments, color);

            // 2. Силуэтная дуга купола от краёв основания в сторону frontDir
            Vector3 baseAxis = Vector3.Cross(viewNormal, f);
            if (baseAxis.sqrMagnitude < 1e-5f) return;
            baseAxis.Normalize();

            Vector3 domeDir = Vector3.Cross(baseAxis, viewNormal).normalized;
            if (Vector3.Dot(domeDir, f) < 0f)
                domeDir = -domeDir;

            int halfSegs = Mathf.Max(10, segments / 2);
            ProjectHalfCircle(cam, center, baseAxis, domeDir, radius, halfSegs, color);
        }

        private void ProjectWireCapsule(Camera cam, Vector3 a, Vector3 b, float radius, int segments, Color color, bool isCylinder = false)
        {
            Vector3 axis = b - a;
            if (axis.sqrMagnitude < 1e-6f)
            {
                ProjectWireSphere(cam, a, radius, segments, color);
                return;
            }
            axis.Normalize();

            Vector3 mid = (a + b) * 0.5f;
            Vector3 viewDir = (mid - cam.transform.position).normalized;
            Vector3 side = Vector3.Cross(axis, viewDir);
            if (side.sqrMagnitude < 1e-6f)
            {
                ProjectWireSphere(cam, a, radius, segments, color);
                return;
            }
            side.Normalize();

            // Две наружные образующие линии по краям относительно камеры
            ProjectLine3(cam, a + side * radius, b + side * radius, color);
            ProjectLine3(cam, a - side * radius, b - side * radius, color);

            if (isCylinder)
            {
                // Полные 3D-окружности на обоих донышках цилиндра (в плоскости side и up)
                Vector3 up = Vector3.Cross(axis, side).normalized;
                int circleSegs = Mathf.Max(16, segments);
                float step = (Mathf.PI * 2f) / circleSegs;

                Vector3 prevOffset = side * radius;
                for (int i = 1; i <= circleSegs; i++)
                {
                    float angle = step * i;
                    Vector3 nextOffset = (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius;
                    ProjectLine3(cam, a + prevOffset, a + nextOffset, color);
                    ProjectLine3(cam, b + prevOffset, b + nextOffset, color);
                    prevOffset = nextOffset;
                }
            }
            else
            {
                // Две полуокружности на торцах капсулы
                int halfSegs = Mathf.Max(8, segments / 2);
                ProjectHalfCircle(cam, a, side, -axis, radius, halfSegs, color);
                ProjectHalfCircle(cam, b, side, axis, radius, halfSegs, color);
            }
        }

        private void ProjectHalfCircle(Camera cam, Vector3 center, Vector3 startAxis, Vector3 apexAxis, float radius, int segments, Color color)
        {
            float step = Mathf.PI / segments;
            Vector3 prev = center + startAxis * radius;
            for (int i = 1; i <= segments; i++)
            {
                float angle = step * i;
                Vector3 next = center + (startAxis * Mathf.Cos(angle) + apexAxis * Mathf.Sin(angle)) * radius;
                ProjectLine3(cam, prev, next, color);
                prev = next;
            }
        }

        private void ProjectCircle(Camera cam, Vector3 center, Vector3 axis1, Vector3 axis2, float radius, int segments, Color color)
        {
            float step = Mathf.PI * 2f / segments;
            Vector3 prev = center + axis1 * radius;
            for (int i = 1; i <= segments; i++)
            {
                float angle = step * i;
                Vector3 next = center + (axis1 * Mathf.Cos(angle) + axis2 * Mathf.Sin(angle)) * radius;
                ProjectLine3(cam, prev, next, color);
                prev = next;
            }
        }
        private void FlushScreenSegments()
        {
            if (_screenSegs.Count == 0) return;
            EnsureMaterial();
            if (_lineMaterial != null)
            {
                GL.PushMatrix();
                GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
                _lineMaterial.SetPass(0);
                GL.Begin(GL.QUADS);
                for (int i = 0; i < _screenSegs.Count; i++)
                {
                    var seg = _screenSegs[i];
                    Vector2 dir = seg.B - seg.A;
                    float len = dir.magnitude;
                    if (len < 0.5f) continue;
                    // Перпендикуляр толщиной 2 пикселя (по 1 px в каждую сторону)
                    Vector2 normal = new Vector2(-dir.y / len, dir.x / len);
                    GL.Color(seg.Color);
                    GL.Vertex(seg.A - normal);
                    GL.Vertex(seg.A + normal);
                    GL.Vertex(seg.B + normal);
                    GL.Vertex(seg.B - normal);
                }
                GL.End();
                GL.PopMatrix();
                return;
            }
            // Резервный вариант через GUI.DrawTexture, если шейдер недоступен
            Color saved = GUI.color;
            Matrix4x4 matrix = GUI.matrix;
            for (int i = 0; i < _screenSegs.Count; i++)
            {
                var seg = _screenSegs[i];
                Vector2 dir = seg.B - seg.A;
                float len = dir.magnitude;
                if (len < 0.5f) continue;
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                GUI.color = seg.Color;
                GUIUtility.RotateAroundPivot(angle, seg.A);
                GUI.DrawTexture(new Rect(seg.A.x, seg.A.y - 1f, len, 2f), Texture2D.whiteTexture);
                GUI.matrix = matrix;
            }
            GUI.color = saved;
        }
    }
}