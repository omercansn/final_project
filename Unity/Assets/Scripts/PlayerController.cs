using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Contrôleur de mouvement du joueur en vue première personne (FPS).
/// Utilise le New Input System pour le déplacement (WASD), le saut (Espace)
/// et applique la gravité via le CharacterController intégré.
/// Le déplacement est relatif à l'orientation de la caméra principale.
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

    // Vérification du contact avec le sol via le CharacterController
    private bool isGrounded;

    void Start()
    {
        controller = GetComponent<CharacterController>();

        // Verrouiller le curseur au centre de l'écran et le masquer
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        HandleMovement();
    }

    /// <summary>
    /// Gère le déplacement du joueur, le saut et la gravité.
    /// Le vecteur de déplacement est calculé relativement à l'orientation
    /// de la caméra, permettant au joueur d'avancer dans la direction
    /// où il regarde.
    /// </summary>
    private void HandleMovement()
    {
        // Vérification du contact au sol
        isGrounded = controller.isGrounded;
        if (isGrounded && velocity.y < 0)
        {
            // Petite force vers le bas pour coller au sol
            velocity.y = -2f;
        }

        // Lecture des entrées via le New Input System
        float x = 0f;
        float z = 0f;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.dKey.isPressed) x += 1f;
            if (Keyboard.current.aKey.isPressed) x -= 1f;
            if (Keyboard.current.wKey.isPressed) z += 1f;
            if (Keyboard.current.sKey.isPressed) z -= 1f;
        }

        // Calcul de la direction relative à l'orientation de la caméra
        Transform camTransform = Camera.main.transform;
        Vector3 forward = camTransform.forward;
        Vector3 right = camTransform.right;

        // Aplatir les vecteurs pour éviter le vol lors d'un regard vers le haut
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 move = (forward * z + right * x);

        // Appliquer le déplacement horizontal
        controller.Move(move * moveSpeed * Time.deltaTime);

        // Saut : calculer la vélocité verticale initiale
        bool jumpPressed = Keyboard.current != null
            && Keyboard.current.spaceKey.wasPressedThisFrame;
        if (jumpPressed && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            AudioManager.Play("jump", 0.7f);
        }

        // Appliquer la gravité
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}
