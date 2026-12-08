using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;



public class ScreenDistortion : MonoBehaviour
{
    
    private static ScreenDistortion instance;
    private static readonly Dictionary<object, float> sources = new Dictionary<object, float>();


    private const float MaxVignetteAlpha = 0.9f;

    //degrees at full strength
    private const float MaxFovWobble = 4f;
    //how fast the effect fades in or out
    private const float BlendSpeed = 2f;
    //below pause and end of shift menus
    private const int CanvasSortOrder = 50;

    private float level;
    private RawImage image;
    private Camera wobbleCam;
    private float lastFovOffset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    
    private static void ResetStatics()
    {
        instance = null;
        sources.Clear();
    }

    public static void Set(object source, float strength)
    {
        if (source == null) return;

        if(strength <-0.001f)
        {
            Clear(source);
            return;
        }

        sources[source] = Mathf.Clamp01(strength);
        if (instance == null) Create();
    }


    public static void Clear(object source)
    {
        if (source != null) sources.Remove(source);
    }

    

    private static void Create()
    {
        var go = new GameObject("ScreenDistortion");
        instance = go.AddComponent<ScreenDistortion>();

    }

    private void Awake()
    {
        var Canvas = gameObject.AddComponent<Canvas>();
        Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        Canvas.sortingOrder = CanvasSortOrder;

        var child = new GameObject("Vignette", typeof(RectTransform));
        child.transform.SetParent(transform, false);

        var rect = (RectTransform)child.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        image = child.AddComponent<RawImage>();
        image.texture = BuildVignetteTexture();
        image.raycastTarget = false; // does not blocks the clicks on menus
        image.color = new Color(0f, 0f, 0f, 0f);
    }

    private void Update()
    {
        float target = 0f;
        foreach (var pair in sources)
        {
            if (pair.Value > target) target = pair.Value;
        }

        level = Mathf.MoveTowards(level, target, BlendSpeed * Time.unscaledDeltaTime);

        //Vignette pulses faster and stronger as it gets worse
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * (2f + 6f * level));
        image.color = new Color(0f, 0f, 0f, level * pulse * MaxVignetteAlpha);

        if(target <= 0f && level <= 0.001f)
        {
            Destroy(gameObject);
        }
    }

    private void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null) return;

        //undo last frame wobble before adding new one so FOV doesn't drift
        if(wobbleCam == cam)
        {
            cam.fieldOfView -= lastFovOffset;
        }

        float wobble = (Mathf.Sin(Time.time * 1.7f) + 0.5f * Mathf.Sin(Time.time * 3.1f)) * 0.67f;
        lastFovOffset = wobble * MaxFovWobble * level;
        cam.fieldOfView += lastFovOffset;
        wobbleCam = cam;
    }

    private void OnDestroy()
    {
        if (wobbleCam != null) wobbleCam.fieldOfView -= lastFovOffset;
        if (instance == this) instance = null;
    }

    //Transparent in middle, dark toward edges
    private static Texture2D BuildVignetteTexture()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var pixels = new Color32[size * size];
        for(int y = 0; y < size; y++)
        {
            for(int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1.25f, d));
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();

        return tex;


    }

}
