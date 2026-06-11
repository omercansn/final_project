using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;

/// <summary>
/// Contrôleur de l'arme du joueur en mode semi-automatique.
/// Gère le tir (clic gauche via wasPressedThisFrame), le lancer de rayon
/// pour la détection de cible, l'animation du projectile et la notification
/// de la télémétrie PDDA (tir effectué, tir réussi).
/// </summary>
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
    public Transform gunBarrelEnd;   // Point de sortie au bout du canon
    public GameObject bulletPrefab;  // Prefab du projectile à assigner via Unity

    private float nextFireTime = 0f;

    void Start()
    {
        // Recherche automatique de la caméra si non assignée
        if (fpsCamera == null)
        {
            fpsCamera = Camera.main;
            Debug.LogWarning(
                "WeaponController : fpsCamera non assignée. "
                + "Utilisation de Camera.main par défaut.");
        }
    }

    void Update()
    {
        // Détection du clic gauche en mode semi-automatique
        bool firePressed = Mouse.current != null
            && Mouse.current.leftButton.wasPressedThisFrame;

        if (firePressed && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireRate;
            Shoot();
        }
    }

    /// <summary>
    /// Exécute un tir : notification télémétrie, effet de bouche,
    /// lancer de rayon et animation du projectile.
    /// En mode top-down, le rayon part de la position du curseur souris.
    /// </summary>
    private void Shoot()
    {
        GameplayTelemetryCollector.ReportShotFired();
        AudioManager.Play("shot");

        if (muzzleFlash != null)
            muzzleFlash.Play();

        // En mode vue de dessus : rayon depuis la position du curseur souris
        // En mode FPS       : rayon depuis le centre de l'écran
        bool isTopDown = GameManager.Instance != null
            && GameManager.Instance.cameraState != null
            && GameManager.Instance.cameraState.IsTopDownActive;

        Ray ray;
        if (isTopDown && Mouse.current != null)
        {
            ray = Camera.main.ScreenPointToRay(
                new Vector3(Mouse.current.position.x.ReadValue(),
                            Mouse.current.position.y.ReadValue(), 0f));
        }
        else
        {
            Vector3 rayOrigin = fpsCamera.ViewportToWorldPoint(
                new Vector3(0.5f, 0.5f, 0.0f));
            ray = new Ray(rayOrigin, fpsCamera.transform.forward);
        }

        // Récupérer tous les impacts et les trier par distance
        RaycastHit[] hits = Physics.RaycastAll(ray, range);
        System.Array.Sort(hits,
            (a, b) => a.distance.CompareTo(b.distance));

        Vector3 targetHitPoint = ray.origin + ray.direction * range;
        EnemyController targetEnemy = null;

        // Trouver le premier impact valide (ignorer le joueur lui-même)
        foreach (RaycastHit h in hits)
        {
            if (h.transform.root == transform.root)
                continue;

            targetHitPoint = h.point;
            targetEnemy = h.collider.GetComponentInParent<EnemyController>();
            break;
        }

        // Lancer l'animation du projectile
        Transform startPoint = (gunBarrelEnd != null)
            ? gunBarrelEnd : transform;
        StartCoroutine(
            AnimateBulletAndHit(
                startPoint.position, targetHitPoint, targetEnemy));
    }

    /// <summary>
    /// Coroutine : anime le projectile du canon vers le point d'impact,
    /// puis applique les dégâts si un ennemi a été touché.
    /// </summary>
    /// <param name="startPos">Position de départ (bout du canon).</param>
    /// <param name="targetPos">Position cible (point d'impact).</param>
    /// <param name="hitEnemy">Ennemi touché, ou null si aucun.</param>
    private IEnumerator AnimateBulletAndHit(
        Vector3 startPos, Vector3 targetPos, EnemyController hitEnemy)
    {
        GameObject bullet = null;

        // Instancier le prefab ou créer une sphère primitive par défaut
        if (bulletPrefab != null)
        {
            bullet = Instantiate(bulletPrefab, startPos, Quaternion.identity);
        }
        else
        {
            bullet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bullet.transform.position = startPos;
            bullet.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);
            // Supprimer le collider pour éviter les collisions parasites
            Destroy(bullet.GetComponent<Collider>());
        }

        // Orienter le projectile vers la cible
        bullet.transform.LookAt(targetPos);

        // Calculer la durée de vol en fonction de la distance et de la vitesse
        float distance = Vector3.Distance(startPos, targetPos);
        float duration = distance / bulletSpeed;
        float elapsed = 0f;

        // Interpolation linéaire de la position du projectile
        while (elapsed < duration && bullet != null)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            bullet.transform.position = Vector3.Lerp(
                startPos, targetPos, t);
            yield return null;
        }

        // Détruire le projectile à l'arrivée
        if (bullet != null)
        {
            Destroy(bullet);
        }

        // Appliquer les dégâts si un ennemi a été touché par le Raycast.
        // Le hit-marker rouge ("kill") est déclenché automatiquement via
        // EnemyController.OnEnemyDied — pas besoin de le gérer ici.
        if (hitEnemy != null)
        {
            GameplayTelemetryCollector.ReportShotHit();
            HitMarkerEffect.FlashHit();
            hitEnemy.TakeDamage(damage);
        }
    }
}
