using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
public sealed class ShotgunSpreadVisualization : MonoBehaviour
{
    private const int PelletCount = 8;
    private const int RingSegments = 48;
    // Play中にゲームカメラ（約4m先）から視認できる太さ。5mmでは1px程度になり見えない。
    private const float PlayModeRayWidth = 0.02f;
    private const float PlayModeMarkerScale = 0.1f;
    private static readonly Color[] PelletColors =
    {
        new Color(1f, 0.2f, 0.18f),
        new Color(0.2f, 0.75f, 1f),
        new Color(1f, 0.82f, 0.16f),
        new Color(0.3f, 1f, 0.38f),
        new Color(1f, 0.35f, 0.88f),
        new Color(0.18f, 1f, 0.92f),
        new Color(1f, 0.5f, 0.16f),
        new Color(0.7f, 0.48f, 1f),
    };

    [SerializeField] private Transform _muzzle;
    [SerializeField] private Material _guideMaterial;
    [SerializeField] private float _displayDistance = 4f;
    [SerializeField] private float _spreadAngle = 15f;
    [SerializeField] private LineRenderer[] _pelletLines = new LineRenderer[PelletCount];
    [SerializeField] private Transform[] _pelletMarkers = new Transform[PelletCount];
    [SerializeField] private LineRenderer _outerRing;
    [SerializeField] private LineRenderer _innerRing;
    [SerializeField] private LineRenderer _centerLine;

    private readonly List<Vector3> _actualImpactPoints = new List<Vector3>(PelletCount);
    private MaterialPropertyBlock _markerProperties;
    private Vector3 _actualOrigin;
    private Vector3 _actualForward;
    private Vector3 _actualRight;
    private Vector3 _actualUp;
    private bool _hasActualImpacts;

    private Transform ShotOrigin
    {
        get
        {
            var module = _muzzle.GetComponentInChildren<ShotgunModule>();
            var point = module != null ? module.transform.Find("FirePoint") : null;
            return point != null ? point : _muzzle;
        }
    }

    private void OnEnable()
    {
        if (_markerProperties == null)
            _markerProperties = new MaterialPropertyBlock();
        RefreshPreview();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
            RefreshPreview();
    }

    private void LateUpdate() => RefreshPreview();

    public void CreateSceneGeometry(Material material)
    {
        _guideMaterial = material;
        if (HasSceneGeometry())
        {
            ApplyMaterial();
            RefreshPreview();
            return;
        }

        _pelletLines = new LineRenderer[PelletCount];
        _pelletMarkers = new Transform[PelletCount];
        for (int i = 0; i < PelletCount; i++)
        {
            _pelletLines[i] = CreateLine($"Pellet {i + 1} Trace", 0.0015f, 2, PelletColors[i]);
            GameObject marker = CreateMarker($"Pellet {i + 1} Impact", material);
            _pelletMarkers[i] = marker.transform;
        }

        _outerRing = CreateLine(
            "15 Degree Cone Boundary",
            0.007f,
            RingSegments + 1,
            new Color(1f, 0.82f, 0.16f));
        _innerRing = CreateLine(
            "Half Cone Guide",
            0.004f,
            RingSegments + 1,
            new Color(0.55f, 0.72f, 0.82f));
        _centerLine = CreateLine(
            "Spread Centerline",
            0.0015f,
            2,
            new Color(0.72f, 0.82f, 0.88f));
        ApplyMaterial();
        RefreshPreview();
    }

    public void ClearActualImpacts()
    {
        _hasActualImpacts = false;
        _actualImpactPoints.Clear();
        RefreshPreview();
    }

    public void ToggleVisibility() => gameObject.SetActive(!gameObject.activeSelf);

    public void ShowActualImpacts(IReadOnlyList<Vector3> impactPoints)
    {
        _actualImpactPoints.Clear();
        // 1フレームに複数回撃った場合は最後の射撃分を表示する。
        int first = Mathf.Max(0, impactPoints.Count - PelletCount);
        for (int i = first; i < impactPoints.Count; i++)
            _actualImpactPoints.Add(impactPoints[i]);
        Transform source = ShotOrigin;
        _actualOrigin = source.position;
        GetBasis(source.forward, out _actualForward, out _actualRight, out _actualUp);
        _hasActualImpacts = true;
        RefreshPreview();
    }

    private bool HasSceneGeometry()
    {
        if (_pelletLines == null || _pelletLines.Length != PelletCount
            || _pelletMarkers == null || _pelletMarkers.Length != PelletCount
            || _outerRing == null || _innerRing == null || _centerLine == null)
            return false;

        for (int i = 0; i < PelletCount; i++)
        {
            if (_pelletLines[i] == null || _pelletMarkers[i] == null)
                return false;
        }
        return true;
    }

    private void RefreshPreview()
    {
        if (_muzzle == null || !HasSceneGeometry())
            return;

        Vector3 origin;
        Vector3 forward;
        Vector3 right;
        Vector3 up;
        if (Application.isPlaying && _hasActualImpacts)
        {
            origin = _actualOrigin;
            forward = _actualForward;
            right = _actualRight;
            up = _actualUp;
        }
        else
        {
            Transform source = ShotOrigin;
            origin = source.position;
            GetBasis(source.forward, out forward, out right, out up);
        }

        UpdateGuideLines(origin, forward, right, up);
        for (int i = 0; i < PelletCount; i++)
        {
            if (Application.isPlaying && _hasActualImpacts)
            {
                if (i < _actualImpactPoints.Count)
                    SetPelletVisual(i, _actualOrigin, _actualImpactPoints[i]);
                else
                    SetPelletVisual(
                        i,
                        origin,
                        GetReferencePoint(i, origin, forward, right, up),
                        new Color(0.55f, 0.62f, 0.68f, 0.45f));
            }
            else
            {
                SetPelletVisual(
                    i,
                    origin,
                    GetReferencePoint(i, origin, forward, right, up));
            }
        }
    }

    private void UpdateGuideLines(Vector3 origin, Vector3 forward, Vector3 right, Vector3 up)
    {
        Vector3 center = origin + forward * _displayDistance;
        float radius = _displayDistance * Mathf.Tan(_spreadAngle * 0.5f * Mathf.Deg2Rad);
        _outerRing.SetPosition(0, center + right * radius);
        _innerRing.SetPosition(0, center + right * radius * 0.5f);
        for (int i = 1; i <= RingSegments; i++)
        {
            float angle = i * Mathf.PI * 2f / RingSegments;
            Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            _outerRing.SetPosition(i, center + radial * radius);
            _innerRing.SetPosition(i, center + radial * radius * 0.5f);
        }

        _centerLine.SetPosition(0, origin);
        _centerLine.SetPosition(1, center);
    }

    private void SetPelletVisual(int index, Vector3 origin, Vector3 point)
    {
        SetPelletVisual(index, origin, point, PelletColors[index]);
    }

    private void SetPelletVisual(int index, Vector3 origin, Vector3 point, Color color)
    {
        LineRenderer line = _pelletLines[index];
        line.enabled = true;
        if (Application.isPlaying)
        {
            line.startWidth = PlayModeRayWidth;
            line.endWidth = PlayModeRayWidth;
        }
        line.SetPosition(0, origin);
        line.SetPosition(1, point);
        line.startColor = color;
        line.endColor = color;
        Transform marker = _pelletMarkers[index];
        marker.position = point;
        if (Application.isPlaying)
            marker.localScale = Vector3.one * PlayModeMarkerScale;
        marker.gameObject.SetActive(true);
        Renderer markerRenderer = marker.GetComponent<Renderer>();
        if (_markerProperties == null)
            _markerProperties = new MaterialPropertyBlock();
        markerRenderer.GetPropertyBlock(_markerProperties);
        _markerProperties.SetColor("_BaseColor", color);
        _markerProperties.SetColor("_Color", color);
        markerRenderer.SetPropertyBlock(_markerProperties);
    }

    private LineRenderer CreateLine(string name, float width, int positionCount, Color color)
    {
        var lineObject = new GameObject(name);
        lineObject.transform.SetParent(transform, false);
        RegisterUndo(lineObject);
        var line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = positionCount;
        line.startWidth = width;
        line.endWidth = width;
        line.sharedMaterial = _guideMaterial;
        line.startColor = color;
        line.endColor = color;
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private GameObject CreateMarker(string name, Material material)
    {
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = name;
        marker.transform.SetParent(transform, false);
        marker.transform.localScale = Vector3.one * 0.09f;
        RegisterUndo(marker);
        marker.GetComponent<Collider>().enabled = false;
        marker.GetComponent<Renderer>().sharedMaterial = material;
        return marker;
    }

    private void ApplyMaterial()
    {
        if (_guideMaterial == null)
            return;
        foreach (LineRenderer line in _pelletLines)
        {
            if (line != null)
                line.sharedMaterial = _guideMaterial;
        }
        for (int i = 0; i < PelletCount; i++)
        {
            if (_pelletLines[i] != null)
            {
                _pelletLines[i].startWidth = 0.005f;
                _pelletLines[i].endWidth = 0.005f;
                _pelletLines[i].startColor = PelletColors[i];
                _pelletLines[i].endColor = PelletColors[i];
            }
            if (_pelletMarkers[i] != null)
                _pelletMarkers[i].localScale = Vector3.one * 0.05f;
        }
        if (_outerRing != null)
        {
            _outerRing.sharedMaterial = _guideMaterial;
            _outerRing.startWidth = _outerRing.endWidth = 0.007f;
            _outerRing.startColor = _outerRing.endColor = new Color(1f, 0.82f, 0.16f);
        }
        if (_innerRing != null)
        {
            _innerRing.sharedMaterial = _guideMaterial;
            _innerRing.startWidth = _innerRing.endWidth = 0.004f;
            _innerRing.startColor = _innerRing.endColor = new Color(0.55f, 0.72f, 0.82f);
        }
        if (_centerLine != null)
        {
            _centerLine.sharedMaterial = _guideMaterial;
            _centerLine.startWidth = _centerLine.endWidth = 0.0015f;
            _centerLine.startColor = _centerLine.endColor = new Color(0.72f, 0.82f, 0.88f);
        }
        foreach (Transform marker in _pelletMarkers)
        {
            if (marker != null)
                marker.GetComponent<Renderer>().sharedMaterial = _guideMaterial;
        }
    }

    private Vector3 GetReferencePoint(
        int index,
        Vector3 origin,
        Vector3 forward,
        Vector3 right,
        Vector3 up)
    {
        float halfAngle = Mathf.Clamp(_spreadAngle * 0.5f, 0f, 180f);
        float angle = halfAngle * Mathf.Sqrt((index + 0.5f) / PelletCount) * Mathf.Deg2Rad;
        float azimuth = index * 137.50776f * Mathf.Deg2Rad;
        Vector3 radial = right * Mathf.Cos(azimuth) + up * Mathf.Sin(azimuth);
        Vector3 direction = (forward * Mathf.Cos(angle) + radial * Mathf.Sin(angle)).normalized;
        return origin + direction * _displayDistance;
    }

    private static void GetBasis(
        Vector3 direction,
        out Vector3 forward,
        out Vector3 right,
        out Vector3 up)
    {
        forward = direction.sqrMagnitude > 0.000001f ? direction.normalized : Vector3.forward;
        right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 0.000001f)
            right = Vector3.Cross(Vector3.forward, forward);
        right.Normalize();
        up = Vector3.Cross(forward, right).normalized;
    }

    private static void RegisterUndo(GameObject sceneObject)
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RegisterCreatedObjectUndo(sceneObject, "Create shotgun spread visualization");
#endif
    }
}
