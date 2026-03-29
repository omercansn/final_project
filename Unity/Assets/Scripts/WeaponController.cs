using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;

public class WeaponController : MonoBehaviour
{
    [Header("Paramètres de l'arme")]
    public float damage = 25f;
    public float range = 100f;
    public float fireRate = 0.2f;
    public float bulletSpeed = 150f; // Vitesse de vol du projectile

    [Header("Références")]
    public Camera fpsCamera;
    public ParticleSystem muzzleFlash;
    public Transform gunBarrelEnd; // Point de sortie au bout du canon
    public GameObject bulletPrefab; // Objet projectile (Sphere/Capsule) à assigner via Unity

    private float nextFireTime = 0f;

    void Start()
    {
        if (fpsCamera == null)
        {
            fpsCamera = Camera.main;
            Debug.LogWarning("WeaponController: fpsCamera non assignée. Recherche de Camera.main par défaut.");
        }
    }

    void Update()
    {
        bool firePressed = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        
        if (firePressed && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireRate;
            Shoot();
        }
    }

    private void Shoot()
    {
        GameplayTelemetryCollector.ReportShotFired();

        if (muzzleFlash != null)
        {
            muzzleFlash.Play();
        }

        Vector3 rayOrigin = fpsCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, 0.0f));
        Ray ray = new Ray(rayOrigin, fpsCamera.transform.forward);

        RaycastHit[] hits = Physics.RaycastAll(ray, range);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        Vector3 targetHitPoint = rayOrigin + (fpsCamera.transform.forward * range);
        EnemyController targetEnemy = null;

        foreach (RaycastHit h in hits)
        {
            if (h.transform.root == transform.root)
                continue;

            targetHitPoint = h.point;
            targetEnemy = h.collider.GetComponentInParent<EnemyController>();
            break;
        }

        Transform startPoint = (gunBarrelEnd != null) ? gunBarrelEnd : transform;
        StartCoroutine(AnimateBulletAndHit(startPoint.position, targetHitPoint, targetEnemy));
    }

    private IEnumerator AnimateBulletAndHit(Vector3 startPos, Vector3 targetPos, EnemyController hitEnemy)
    {
        GameObject bullet = null;

        // Si un prefab est assigné, l'instancier, sinon créer une sphère primitive
        if (bulletPrefab != null)
        {
            bullet = Instantiate(bulletPrefab, startPos, Quaternion.identity);
        }
        else
        {
            bullet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bullet.transform.position = startPos;
            bullet.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);
            Destroy(bullet.GetComponent<Collider>()); // Supprimer le collider pour éviter les collisions
        }

        // Orienter le bout du projectile vers la cible (utile si c'est une capsule/cône)
        bullet.transform.LookAt(targetPos);

        float distance = Vector3.Distance(startPos, targetPos);
        float duration = distance / bulletSpeed; // Temps de vol basé sur la vitesse
        float elapsed = 0f;

        while (elapsed < duration && bullet != null)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            bullet.transform.position = Vector3.Lerp(startPos, targetPos, t);
            yield return null;
        }

        // Le projectile a atteint la cible (destruction visuelle)
        if (bullet != null)
        {
            Destroy(bullet);
        }

        // Si le calcul initial (Raycast) prévoyait de toucher un ennemi, appliquer les dégâts maintenant :
        if (hitEnemy != null)
        {
            GameplayTelemetryCollector.ReportShotHit();
            hitEnemy.TakeDamage(damage);
        }
    }
}
