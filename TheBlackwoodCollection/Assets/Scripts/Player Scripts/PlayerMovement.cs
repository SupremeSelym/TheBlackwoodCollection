using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using UnityEngine.UI;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : NetworkBehaviour
{
    [SerializeField] private float WalkSpeed = 5.5f;
    [SerializeField] private float RunSpeed = 9.0f;
    [SerializeField] private float currentMoveSpeed = 0f;
    [SerializeField][Min(0)] private float GravityMultiplier = 3f;
    [SerializeField][Min(0)] private float JumpMultiplier = 1f;
    private float vert_velocity = 0f;
    private float wasGrounded = 0f;
    private float jumpLimit = 0f;
    private int groundMask = 0;
    private bool isGravityOK = false;
    private CharacterController characterController;

    private InputAction moveInput;
    private InputAction sprintInput;
    private InputAction jumpInput;

    public float maxStamina = 100f;
    public float currentStamina;
    public float staminaDrainRate = 25f;
    public float staminaRegenRate = 15f;
    [SerializeField] private GameObject staminaCanvasObject;
    [SerializeField] private Image staminaBarImage;
    [SerializeField] private float exhaustionDelay = 2f; // How many seconds to wait before regenerating
    private float exhaustionTimer = 0f;
    private bool isExhausted = false;

    //private float currentMoveSpeed = 0f;
    private Vector3 moveDirection = Vector3.zero;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        characterController = GetComponent<CharacterController>();
        moveInput = InputSystem.actions.FindAction("Move");
        sprintInput = InputSystem.actions.FindAction("Sprint");
        jumpInput = InputSystem.actions.FindAction("Jump");
        currentMoveSpeed = WalkSpeed;
        currentStamina = maxStamina;
        groundMask = LayerMask.GetMask("Ground");

        if (!IsOwner)
        {
            if (staminaCanvasObject != null)
            {
                staminaCanvasObject.SetActive(false);
            }
        }
    }

    // Update is called once per frame
    void Update()
    {
        if(!IsOwner) return;
        if(PauseMenu.GameIsPaused) return;
        if (JournalUI.IsOpen) return;

        Vector2 moveVector = moveInput.ReadValue<Vector2>();
        ApplyJump();
        HandleMovement(moveVector);
        StartSprint();
        UpdateStaminaUI();


    } 

    void FixedUpdate()
    {
        // Disable player gravity if the player isn't grounded and there's no floor collider below the player
        if (!characterController.isGrounded && !Physics.Raycast(transform.position + Vector3.up, Vector3.down, 50f, groundMask))
        {
            isGravityOK = false;
        }
        else 
            isGravityOK = true;
    }

    private void ApplyGravity()
    {
        // Set vertical velocity to 0 and don't apply gravity if isGravityOK == false
        if (!isGravityOK)
        {
            vert_velocity = 0.0f;
            return;
        }
        jumpLimit -= Time.deltaTime;
        if (characterController.isGrounded && vert_velocity < 0.0f)
        {
            vert_velocity = 0.0f;
            wasGrounded = 0.15f;
        }
        else
        {
            wasGrounded -= Time.deltaTime;
            if (wasGrounded < 0.0f ) wasGrounded = 0.0f;
            vert_velocity += Physics.gravity.y * GravityMultiplier * Time.deltaTime;
        }
    }

    private void HandleMovement(Vector2 moveVector)
    {
        Vector3 forward = transform.TransformDirection(Vector3.forward);
        Vector3 right = transform.TransformDirection(Vector3.right);

        float oldY = moveDirection.y;

        Vector2 newSpeed = new Vector2(moveVector.y * currentMoveSpeed, moveVector.x * currentMoveSpeed);

        moveDirection = (forward * newSpeed.x) + (right * newSpeed.y);
        ApplyGravity();
        moveDirection.y = vert_velocity;

        characterController.Move(moveDirection * Time.deltaTime);
    }

    private void StartSprint()
    {
        // Check if the input is pressed AND the player is not exhausted
        bool isTryingToSprint = sprintInput.IsPressed() && !isExhausted;

        if (isTryingToSprint && currentStamina > 0f)
        {
            // Sprinting
            currentMoveSpeed = RunSpeed;

            // Drain stamina smoothly over time
            currentStamina -= staminaDrainRate * Time.deltaTime;

            // If stamina hits 0, trigger exhaustion and reset the delay timer
            if (currentStamina <= 0f)
            {
                currentStamina = 0f;
                isExhausted = true;
                exhaustionTimer = 0f;
            }
        }
        else
        {
            // Walking / Not Sprinting
            currentMoveSpeed = WalkSpeed;

            // If the player hit exhaustion, wait for the delay time before regenerating
            if (isExhausted)
            {
                exhaustionTimer += Time.deltaTime;

                // Once the wait time is met, clear exhaustion so it can start refilling
                if (exhaustionTimer >= exhaustionDelay)
                {
                    isExhausted = false;
                    exhaustionTimer = 0f;
                }
            }
            else
            {
                // Regenerate stamina normally if not exhausted and not full
                if (currentStamina < maxStamina)
                {
                    currentStamina += staminaRegenRate * Time.deltaTime;
                    currentStamina = Mathf.Clamp(currentStamina, 0f, maxStamina);
                }
            }
        }
    }

    private void ApplyJump()
    {
        // Checking that jump input was pressed, and that the controller was grounded (or recently on the grounded for coyote time)
        if (jumpInput.IsPressed() && jumpLimit <= 0f && (characterController.isGrounded || wasGrounded > 0))
        {
            vert_velocity = -JumpMultiplier * Physics.gravity.y;
            wasGrounded = -1.0f;
            jumpLimit = 0.15f;
        }
    }

    private void UpdateStaminaUI()
    {
        if (staminaBarImage != null)
        {
            staminaBarImage.fillAmount = currentStamina / maxStamina;
        }
    }

}
