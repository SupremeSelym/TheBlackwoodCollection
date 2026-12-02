using System.Collections;
using UnityEngine;


//Containment drains constantly; player has to press and hold to soothe it
//agitated -> scream starts, vision blurs a little and shakes a little
//Critical -> louder screams, heavy blur and shake
//Breached -> the souls "break free"


public class UrnOfSoulsArtifact : ArtifactBase
{

    //ActionId 1 is holding the soothe button on the urn

    private const int HoldSootheAction = 1;

    [Header("Soothe")]
    [Tooltip("Containment restored per soothe request. The player's hold code sends one request " + "every -0.1s, so 2 here is about 20 containment per second while holding.")]
    
    [SerializeField] private float holdSootheAmount = 2;
    [Tooltip("Off = once the urn shatters, soothing does nothing an the souls stay free. " + "On = any soothe recontains it (ArtifactBase's default behavior).")]
    [SerializeField] private bool canRecontainAfterShatter = false;

    [Header("Visuals (local, per player)")]
    [SerializeField] private GameObject intactVisual;
    [SerializeField] private GameObject brokenVisual;

    [Header("Screams")]
    [Tooltip("2D looping scream. Spatial Blend = 0 so it covers everything else.")]
    [SerializeField] private AudioSource screamSource;
    [SerializeField] private AudioSource shatterSource;
    [SerializeField, Range(0f, 1f)] private float agitatedVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] private float criticalVolume = 1f;


    [Header("Vision effects")]
    [SerializeField] private float agitatedShake = 0.01f;
    [SerializeField] private float criticalShake = 0.05f;
    [SerializeField] private float effectBlend = 2f;


    private Coroutine effectRoutine;

    //0 calm, 0..1 effect strength
    private float targetIntensity;
    private float intensity;
    private float shakeAmount;
    private Vector3 lastShakeOffset;

    protected override float ProcessSoothe(CharacterController player, int ActionId)
    {
        //Returning 0 here keepts a shattered urn shattered
        if(State.Value == ArtifactState.Breached && !canRecontainAfterShatter)
        {
            return 0f;
        }
        if(ActionId == HoldSootheAction)
        {
            return holdSootheAmount;
       
        }
        return 0f;

    
    }

    //Server side
    protected override void OnBreached()
    {
        
        //Server only where the souls "break free" Spawn entity / start hazard
        Debug.Log("[Urn] The urn shattered. Souls are free.");


    }

    //client side
    protected override void OnStateChangedLocal(ArtifactState prev, ArtifactState next)
    {
        switch (next)
        {
            case ArtifactState.Contained:
                targetIntensity = 0f;
                shakeAmount = 0f;
                break;

            case ArtifactState.Agitated:
                targetIntensity = agitatedVolume;
                shakeAmount = agitatedShake;
                break;

            case ArtifactState.Critical:

            case ArtifactState.Breached:
                targetIntensity = criticalVolume;
                shakeAmount = criticalShake;
                break;

        }

        if(next == ArtifactState.Breached)
        {
            if (intactVisual != null) intactVisual.SetActive(false);
            if(brokenVisual != null) brokenVisual.SetActive(true);
            if (shatterSource != null) shatterSource.Play();
        }

        else if(prev == ArtifactState.Breached)
        {
            if (intactVisual != null) intactVisual.SetActive(true);
            if (brokenVisual != null) brokenVisual.SetActive(false);

        }

        if (effectRoutine == null) effectRoutine = StartCoroutine(EffectRoutine());
    }

    private IEnumerator EffectRoutine()
    {

        if (screamSource != null && !screamSource.isPlaying) {

            screamSource.loop = true;
            screamSource.volume = 0f;
            screamSource.Play();
        }

        while (true)
        {
            intensity = Mathf.MoveTowards(intensity, targetIntensity, effectBlend * Time.deltaTime);

            if (screamSource != null) screamSource.volume = intensity;
            ScreenDistortion.Set(this, intensity);

            yield return new WaitForEndOfFrame();
            ApplyShake();

            if (targetIntensity <= 0f && intensity <= 0.001f)
            {
                break;
            }
            
        }
        ApplyShake(clear: true);
        if (screamSource != null) screamSource.Stop();
        ScreenDistortion.Clear(this);
        effectRoutine = null;
    }
    
    private void ApplyShake(bool clear = false)
    {
        var cam = Camera.main;
        if (cam == null) return;

        //Remove the last frame's offset first so the shake doesn't drift the camera
        cam.transform.localPosition -= lastShakeOffset;
        lastShakeOffset = Vector3.zero;
        if (clear) return;

        float amount = shakeAmount * (intensity > 0f 
            ? Mathf.Clamp01(intensity / Mathf.Max(0.01f, targetIntensity)) : 0f);

        lastShakeOffset = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * amount;
        cam.transform.localPosition += lastShakeOffset;

    }

    private void OnDisable()
    {
        ApplyShake(clear: true);

        ScreenDistortion.Clear(this);
    }



}
