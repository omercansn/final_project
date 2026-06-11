using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Contrôleur de mouvement du joueur en vue première personne (FPS).
/// Utilise le New Input System pour le déplacement (WASD), le saut (Espace)
/// et applique la gravité via le CharacterController intégré.
///
/// La touche V bascule entre le mode FPS et le mode vue de dessus (top-down).
/// En mode top-down, le déplacement est relatif aux axes du monde (non à la
/// caméra) car la caméra pointe verticalement vers le bas — la projection de
/// son forward sur le plan horizontal serait nulle.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Mouvement")]
    public float moveSpeed = 6f;
    public float gravity = -9.81f;
    public float jumpHeight = 1.5f;

    private CharacterController controller;
    private Vector3 velocity;
    private bool isGrounded;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        HandleMovement();

        bool isTopDown = GameManager.Instance != null
            && GameManager.Instance.cameraState != null
            && GameManager.Instance.cameraState.IsTopDownActive;

        if (isTopDown)
            HandleTopDownAim();
    }

    // ----------------------------------------------------------------
    //  Visée top-down : le joueur tourne vers le curseur souris
    // ----------------------------------------------------------------

    private void HandleTopDownAim()
    {
        if (Mouse.current == null || Camera.main == null) return;

        // Rayon depuis la position du curseur vers le plan horizontal du joueur
        Ray ray = Camera.main.ScreenPointToRay(
            new Vector3(Mouse.current.position.x.ReadValue(),
                        Mouse.current.position.y.ReadValue(), 0f));

        Plane groundPlane = new Plane(Vector3.up, transform.position);
        if (groundPlane.Raycast(ray, out float dist))
        {
            Vector3 worldPoint = ray.GetPoint(dist);
            Vector3 dir = worldPoint - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    // ----------------------------------------------------------------
    //  Mouvement
    // ----------------------------------------------------------------

    private void HandleMovement()
    {
        isGrounded = controller.isGrounded;
        if (isGrounded && velocity.y < 0)
            velocity.y = -2f;

        float x = 0f;
        float z = 0f;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.dKey.isPressed) x += 1f;
            if (Keyboard.current.aKey.isPressed) x -= 1f;
            if (Keyboard.current.wKey.isPressed) z += 1f;
            if (Keyboard.current.sKey.isPressed) z -= 1f;
        }

        Vector3 move;

        bool isTopDown = GameManager.Instance != null
            && GameManager.Instance.cameraState != null
            && GameManager.Instance.cameraState.IsTopDownActive;

        if (isTopDown)
        {
            // Seul W actif : x (A/S/D) remis à zéro, déplacement avant uniquement.
            // Comme HandleTopDownAim() oriente le joueur vers la souris,
            // W va toujours dans la direction de la souris.
            float forwardOnly = Mathf.Max(0f, z); // W=+1, S désactivé
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            move = fwd * forwardOnly;
        }
        else
        {
            Transform camTransform = Camera.main.transform;
            Vector3 forward = camTransform.forward;
            Vector3 right   = camTransform.right;
            forward.y = 0f;
            right.y   = 0f;
            forward.Normalize();
            right.Normalize();
            move = forward * z + right * x;
        }

        controller.Move(move * moveSpeed * Time.deltaTime);

        bool jumpPressed = Keyboard.current != null
            && Keyboard.current.spaceKey.wasPressedThisFrame;
        if (jumpPressed && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            AudioManager.Play("jump", 0.7f);
        }

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}
