using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class HeadlessMaiden : ArtifactBase
{
    [Header("Headless Maiden - Movement")]
    [Tooltip("Movement speed in units/sec when not being watched.")]
    [SerializeField] private float moveSpeed = 4.5f;

    [Tooltip("Extra speed multiplier when in Critical or Breached states.")]
    [SerializeField] private float agitatedOrBreachedSpeedMultiplier = 1.35f;

    [Tooltip("How close the Maiden gets to a player before stopping.")]
    [SerializeField] private float stoppingDistance = 1.75f;

    [Tooltip("If true, moves even while Contained; if false, only moves outside Contained.")]
    [SerializeField] private bool activeFromSpawn = true;

    [Header("Headless Maiden - Gaze Detection")]
    [Tooltip("Half-angle in degrees of a player's view cone (e.g., 55 = ~110 deg total FOV).")]
    [SerializeField] private float viewHalfAngleDegrees = 55f;

    [Tooltip("Maximum distance a player can spot the Maiden from.")]
    [SerializeField] private float maxSightDistance = 30f;

    [Tooltip("Layers that block a player's line of sight (e.g., walls/obstacles). Leave as Nothing if not using layers.")]
    [SerializeField] private LayerMask obstructionMask = 0;

    [Tooltip("Height offset for eye/target checks so raycasts don't clip the floor.")]
    [SerializeField] private float eyeHeightOffset = 1.5f;

    [Header("Headless Maiden - Placeholder Containment & Breach")]
    [Tooltip("Keyboard key used for quick placeholder soothing near the Maiden.")]
    [SerializeField] private Key interactKey = Key.E;

    [Tooltip("Default actionId sent to RequestSootheRpc when pressing the interact key.")]
    [SerializeField] private int defaultSootheActionId = 1;

    [Tooltip("Visual root or renderers to hide when she breaches containment.")]
    [SerializeField] private GameObject visualRoot;

    [Header("Headless Maiden - Debug Logs")]
    [Tooltip("How often (in seconds) to print remaining time until breach in the Console.")]
    [SerializeField] private float breachCountdownLogInterval = 1f;

    private readonly List<CharacterController> playerCache = new();
    private readonly NetworkVariable<bool> isVanishedOnBreach = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private float nextBreachLogTimer;

    protected override void OnServerSpawn()
    {
        isVanishedOnBreach.Value = false;
        nextBreachLogTimer = 0f;
        SetMaidenVisibleServer(true);
    }

    protected override void OnServerTick(float dt)
    {
        LogTimeUntilBreach(dt);

        if (isVanishedOnBreach.Value)
            return;

        if (!activeFromSpawn && State.Value == ArtifactState.Contained)
            return;

        // If ANY connected player is currently looking at the Maiden, freeze movement.
        if (IsAnyPlayerLookingAtMe())
            return;

        CharacterController targetPlayer = FindNearestPlayer();
        if (targetPlayer == null)
            return;

        MoveTowardPlayer(targetPlayer, dt);
    }

    private void LateUpdate()
    {
        if (!IsSpawned || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            return;

        if (Keyboard.current != null && Keyboard.current[interactKey].wasPressedThisFrame)
        {
            TrySootheLocalPlayer(defaultSootheActionId);
        }
    }

    protected override void OnBreached()
    {
        // Placeholder breach behavior: disappear when containment breaks.
        isVanishedOnBreach.Value = true;
        SetMaidenVisibleServer(false);
        Debug.Log($"[HeadlessMaiden] {gameObject.name} breached containment and disappeared.");
    }

    protected override void OnRestoreContainment()
    {
        // Bring her back if containment is restored while vanished from a breach.
        if (isVanishedOnBreach.Value && State.Value != ArtifactState.Breached)
        {
            isVanishedOnBreach.Value = false;
            SetMaidenVisibleServer(true);
            Debug.Log($"[HeadlessMaiden] {gameObject.name} recontained and reappeared.");
        }
    }

    protected override void OnStateChangedLocal(ArtifactState prev, ArtifactState next)
    {
        ApplyVisualVisibility(next != ArtifactState.Breached && !isVanishedOnBreach.Value);
    }

    /// <summary>
    /// Can also be called externally by another interact script on the local player.
    /// </summary>
    public bool TrySootheLocalPlayer(int actionId = -1)
    {
        if (!IsSpawned || NetworkManager.Singleton == null)
            return false;

        NetworkObject localPlayerObj = NetworkManager.Singleton.LocalClient?.PlayerObject;
        if (localPlayerObj == null)
            return false;

        CharacterController localCc = localPlayerObj.GetComponent<CharacterController>();
        if (localCc == null)
            return false;

        float maxRange = data != null ? data.InteractRange : 3.5f;
        float dist = Vector3.Distance(localCc.transform.position, transform.position);
        if (dist > maxRange)
            return false;

        int resolvedActionId = actionId < 0 ? defaultSootheActionId : actionId;
        Debug.Log($"[HeadlessMaiden] Interacted with {gameObject.name} (key={interactKey}, actionId={resolvedActionId}, distance={dist:F2}m, containment={Containment.Value:F1}).");
        RequestSootheRpc(resolvedActionId);
        return true;
    }

    private void LogTimeUntilBreach(float dt)
    {
        if (data == null || State.Value == ArtifactState.Breached)
            return;

        nextBreachLogTimer -= dt;
        if (nextBreachLogTimer > 0f)
            return;

        nextBreachLogTimer = Mathf.Max(0.25f, breachCountdownLogInterval);

        float breachContainment = data.BreachThreshold * data.MaxContainment;
        float remainingContainment = Mathf.Max(0f, Containment.Value - breachContainment);
        float decayRate = GetDecayRate();

        if (decayRate <= 0.0001f)
        {
            Debug.Log($"[HeadlessMaiden] State={State.Value} | Containment={Containment.Value:F1}/{data.MaxContainment:F1} | Time until breach: Infinite (decay rate is 0).");
            return;
        }

        float secondsUntilBreach = remainingContainment / decayRate;
        Debug.Log($"[HeadlessMaiden] State={State.Value} | Containment={Containment.Value:F1}/{data.MaxContainment:F1} | Time until breach: {secondsUntilBreach:F1}s");
    }

    private void SetMaidenVisibleServer(bool visible)
    {
        ApplyVisualVisibility(visible);

        if (TryGetComponent<CharacterController>(out var cc))
        {
            cc.enabled = visible;
        }
    }

    private void ApplyVisualVisibility(bool visible)
    {
        if (visualRoot != null)
        {
            visualRoot.SetActive(visible);
            return;
        }

        var renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = visible;
        }
    }

    private void MoveTowardPlayer(CharacterController targetPlayer, float dt)
    {
        Vector3 currentPos = transform.position;
        Vector3 targetPos = targetPlayer.transform.position;

        Vector3 flatTarget = new Vector3(targetPos.x, currentPos.y, targetPos.z);
        Vector3 toTarget = flatTarget - currentPos;
        float distance = toTarget.magnitude;

        if (distance <= stoppingDistance)
            return;

        Vector3 direction = toTarget / distance;
        float speed = moveSpeed;

        if (State.Value == ArtifactState.Critical || State.Value == ArtifactState.Breached)
        {
            speed *= agitatedOrBreachedSpeedMultiplier;
        }

        if (TryGetComponent<CharacterController>(out var selfController))
        {
            selfController.Move(direction * (speed * dt));
        }
        else
        {
            transform.position += direction * (speed * dt);
        }

        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion lookRot = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, 12f * dt);
        }
    }

    private bool IsAnyPlayerLookingAtMe()
    {
        RefreshPlayerCache();

        Vector3 maidenTargetPoint = transform.position + Vector3.up * (transform.localScale.y * 0.5f);
        float cosThreshold = Mathf.Cos(viewHalfAngleDegrees * Mathf.Deg2Rad);

        for (int i = 0; i < playerCache.Count; i++)
        {
            CharacterController player = playerCache[i];
            if (player == null || !player.enabled || !player.gameObject.activeInHierarchy)
                continue;

            Vector3 playerEyePos = player.transform.position + Vector3.up * eyeHeightOffset;
            Vector3 toMaiden = maidenTargetPoint - playerEyePos;
            float dist = toMaiden.magnitude;

            if (dist > maxSightDistance || dist <= 0.001f)
                continue;

            Vector3 dirToMaiden = toMaiden / dist;
            Vector3 lookForward = player.transform.forward;
            lookForward.y = 0f;
            if (lookForward.sqrMagnitude < 0.0001f)
                lookForward = player.transform.forward;
            else
                lookForward.Normalize();

            float dot = Vector3.Dot(lookForward, dirToMaiden);
            if (dot < cosThreshold)
                continue;

            if (obstructionMask.value != 0)
            {
                if (Physics.Linecast(playerEyePos, maidenTargetPoint, obstructionMask, QueryTriggerInteraction.Ignore))
                    continue;
            }

            return true;
        }

        return false;
    }

    private CharacterController FindNearestPlayer()
    {
        RefreshPlayerCache();

        CharacterController nearest = null;
        float bestDistSqr = float.MaxValue;
        Vector3 myPos = transform.position;

        for (int i = 0; i < playerCache.Count; i++)
        {
            CharacterController player = playerCache[i];
            if (player == null || !player.enabled || !player.gameObject.activeInHierarchy)
                continue;

            float distSqr = (player.transform.position - myPos).sqrMagnitude;
            if (distSqr < bestDistSqr)
            {
                bestDistSqr = distSqr;
                nearest = player;
            }
        }

        return nearest;
    }

    private void RefreshPlayerCache()
    {
        playerCache.Clear();

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            foreach (var kvp in NetworkManager.Singleton.ConnectedClients)
            {
                NetworkClient client = kvp.Value;
                if (client?.PlayerObject != null)
                {
                    var cc = client.PlayerObject.GetComponent<CharacterController>();
                    if (cc != null)
                        playerCache.Add(cc);
                }
            }
        }
        else
        {
            var found = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
            playerCache.AddRange(found);
        }
    }

    protected override float ProcessSoothe(CharacterController player, int actionId)
    {
        if (Data == null)
            return 0f;

        float restoreAmount = actionId switch
        {
            1 => Data.RecontainAmount,
            _ => Data.RecontainAmount * 0.5f
        };

        Debug.Log($"[HeadlessMaiden] Soothe processed on server for {gameObject.name}: restoring {restoreAmount:F1} containment.");
        return restoreAmount;
    }
}