using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

/// <summary>E-6 裂傷エフェクト。</summary>
[DisallowMultipleComponent]
public sealed class LacerationEffect : MonoBehaviour, IPlayableEffect
{
    const float DefaultDuration = 0.8f;
    const int Segments = 96;
    const int LayerCount = 5;
    [FormerlySerializedAs("slashShader")]
    [SerializeField] private Shader _shader;
    [SerializeField, Min(0.05f)] private float _duration = DefaultDuration;
    [SerializeField, Min(0.01f)] private float _size = 1f;

    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int AgeId = Shader.PropertyToID("_Age");
    readonly MeshRenderer[] renderers = new MeshRenderer[LayerCount];
    readonly Mesh[] meshes = new Mesh[LayerCount];
    Material material;
    MaterialPropertyBlock properties;
    float elapsed;
    bool _loggedMissingReferenceError;

    public bool IsPlaying { get; private set; }

    void OnEnable()
    {
        if (Application.isPlaying)
            EnsureCreated();
    }

    void Update()
    {
        if (!IsPlaying) return;
        Advance(Time.deltaTime);
    }

    void Advance(float deltaTime)
    {
        elapsed += deltaTime;
        float duration = Mathf.Max(0.05f, _duration);
        if (elapsed >= duration) { Stop(); return; }
        ApplyFrame(elapsed / duration);
    }

    public void Play()
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        if (material == null)
            return;

        elapsed = 0f;
        IsPlaying = true;
        ApplyFrame(0f);
    }

    public void Stop()
    {
        IsPlaying = false;
        elapsed = 0f;
        foreach (var renderer in renderers)
            if (renderer != null) renderer.enabled = false;
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    internal void ApplyEditorPreview(float progress)
    {
        if (Application.isPlaying)
            return;

        EnsureCreated();
        ApplyFrame(Mathf.Clamp01(progress));
    }

    void OnDisable()
    {
        IsPlaying = false;
        elapsed = 0f;
        foreach (var renderer in renderers)
            if (renderer != null) renderer.enabled = false;
    }

    void OnDestroy()
    {
        for (int i = 0; i < LayerCount; i++)
        {
            if (renderers[i] != null)
            {
                if (Application.isPlaying) Destroy(renderers[i].gameObject);
                else DestroyImmediate(renderers[i].gameObject);
            }
            if (meshes[i] != null)
            {
                if (Application.isPlaying) Destroy(meshes[i]);
                else DestroyImmediate(meshes[i]);
            }
        }
        if (material == null) return;
        if (Application.isPlaying) Destroy(material);
        else DestroyImmediate(material);
    }

    void EnsureCreated()
    {
        if (material != null || !gameObject.scene.IsValid()) return;
        if (_shader == null)
        {
            if (!_loggedMissingReferenceError)
            {
                _loggedMissingReferenceError = true;
                Debug.LogError("[LacerationEffect] Shader参照が未設定のため生成しません。", this);
            }
            return;
        }

        material = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave };
        properties = new MaterialPropertyBlock();
        for (int i = 0; i < LayerCount; i++)
        {
            meshes[i] = i < 2 ? CreateQuad(i) : i == 2 ? CreateArc() : CreateShards(i == 4);
            string[] names = { "Crimson Glow", "Torn Afterimage", "Sweeping Blade", "Crossed Impact", "Flying Splinters" };
            var child = new GameObject(names[i]) { hideFlags = HideFlags.HideAndDontSave };
            child.transform.SetParent(transform, false);
            child.layer = gameObject.layer;
            child.AddComponent<MeshFilter>().sharedMesh = meshes[i];
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = i;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            renderers[i] = renderer;
        }
    }

    void ApplyFrame(float age)
    {
        if (material == null) return;
        for (int i = 0; i < LayerCount; i++)
        {
            var renderer = renderers[i];
            renderer.transform.localScale = Vector3.one * Mathf.Max(0.01f, _size);
            renderer.enabled = true;
            properties.Clear();
            properties.SetFloat(LayerId, i);
            properties.SetFloat(AgeId, age);
            renderer.SetPropertyBlock(properties);
        }
    }

    static Mesh CreateArc()
    {
        var vertices = new Vector3[(Segments + 1) * 2];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[Segments * 6];
        for (int i = 0; i <= Segments; i++)
        {
            float t = i / (float)Segments;
            float angle = Mathf.Lerp(-112f, 126f, t) * Mathf.Deg2Rad;
            float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 0.8f);
            float width = .65f * taper * Mathf.Lerp(.65f, 1.1f, t);
            var radial = new Vector3(Mathf.Sin(angle), -Mathf.Cos(angle), 0f);
            Vector3 outer = new Vector3(radial.x * 1.48f, radial.y * .86f + .23f, 0);
            Vector3 inner = outer - new Vector3(radial.x, radial.y * .85f, 0) * width;
            outer.y += outer.x * .2f;
            inner.y += inner.x * .2f;
            vertices[i * 2] = inner;
            vertices[i * 2 + 1] = outer;
            uv[i * 2] = new Vector2(t, 0f);
            uv[i * 2 + 1] = new Vector2(t, 1f);
            if (i == Segments) continue;
            int n = i * 6, v = i * 2;
            triangles[n] = v; triangles[n + 1] = v + 1; triangles[n + 2] = v + 3;
            triangles[n + 3] = v; triangles[n + 4] = v + 3; triangles[n + 5] = v + 2;
        }
        var mesh = MakeMesh("E6 Sweeping Blade", vertices, uv, triangles);
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(3.6f, 3f, .1f));
        return mesh;
    }

    static Mesh CreateQuad(int layer)
    {
        float x = layer == 0 ? 1.9f : 1.65f;
        float y = layer == 0 ? 1.35f : 1.05f;
        return MakeMesh("E6 Atmosphere", new[] { new Vector3(-x,-y,0), new Vector3(x,-y,0), new Vector3(x,y,0), new Vector3(-x,y,0) },
            new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }, new[] { 0,1,2,0,2,3 });
    }

    static Mesh CreateShards(bool flying)
    {
        int count = flying ? 19 : 6;
        var vertices = new Vector3[count * 4];
        var uv = new Vector2[vertices.Length];
        var data = new Vector2[vertices.Length];
        var triangles = new int[count * 6];
        for (int i = 0; i < count; i++)
        {
            float seed = Mathf.Repeat(i * .618034f + .17f, 1f);
            float angle = (flying ? i * 137.508f + seed*27 : i < 4 ? 43f + i * 90f : 12f + (i-4)*180f) * Mathf.Deg2Rad;
            var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            var side = new Vector3(-direction.y, direction.x, 0);
            float length = flying ? Mathf.Lerp(.035f,.27f,seed*seed) : i < 4 ? 1.55f+seed*.32f : .72f;
            float width = flying ? .008f + seed*.02f : .08f + seed*.09f;
            var origin = new Vector3(.08f,-.3f,0) + direction * (flying ? .15f + seed*.4f : -.12f);
            int v = i*4;
            vertices[v] = origin;
            vertices[v+1] = origin + direction*length*.16f + side*width;
            vertices[v+2] = origin + direction*length;
            vertices[v+3] = origin + direction*length*.34f - side*width*.72f;
            uv[v] = new Vector2(0,.5f); uv[v+1] = new Vector2(.16f,1);
            uv[v+2] = new Vector2(1,.5f); uv[v+3] = new Vector2(.34f,0);
            for(int j=0;j<4;j++) data[v+j] = new Vector2(angle,seed);
            int n=i*6;
            triangles[n]=v; triangles[n+1]=v+1; triangles[n+2]=v+2;
            triangles[n+3]=v; triangles[n+4]=v+2; triangles[n+5]=v+3;
        }
        var mesh = MakeMesh(flying ? "E6 Splinters" : "E6 Impact",vertices,uv,triangles);
        mesh.uv2 = data;
        mesh.bounds = new Bounds(Vector3.zero,Vector3.one*8);
        return mesh;
    }

    static Mesh MakeMesh(string name, Vector3[] vertices, Vector2[] uv, int[] triangles)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }
}
