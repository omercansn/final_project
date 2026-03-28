using UnityEngine;
using UnityEngine.InputSystem;

public class WeaponController : MonoBehaviour
{
    [Header("Weapon Settings")]
    public float damage = 25f;
    public float range = 100f;
    public float fireRate = 0.2f; // Seconds between shots

    [Header("References")]
    public Camera fpsCamera;
    public ParticleSystem muzzleFlash;

    private float nextFireTime = 0f;

    void Start()
    {
        if (fpsCamera == null)
        {
            fpsCamera = Camera.main;
            Debug.LogWarning("WeaponController: fpsCamera not assigned. Found Camera.main automatically.");
        }
    }

    void Update()
    {
        // Handle firing using New Input System
        bool firePressed = Mouse.current != null && Mouse.current.leftButton.isPressed;
        
        if (firePressed && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireRate;
            Shoot();
        }
    }

    private void Shoot()
    {
        // Report shot fired to PDDA Telemetry
        GameplayTelemetryCollector.ReportShotFired();

        // Optional visual effect
        if (muzzleFlash != null)
        {
            muzzleFlash.Play();
        }

        // Raycast from exact center of screen
        Vector3 rayOrigin = fpsCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, 0.0f));
        Ray ray = new Ray(rayOrigin, fpsCamera.transform.forward);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, range))
        {
            // Debug hit in console
            Debug.Log("Hit: " + hit.transform.name);

            // Did we hit an enemy?
            EnemyController enemy = hit.transform.GetComponent<EnemyController>();
            if (enemy != null)
            {
                // We got a hit on a target that counts!
                GameplayTelemetryCollector.ReportShotHit();
                
                // Apply damage
                enemy.TakeDamage(damage);
            }
        }
    }
}
