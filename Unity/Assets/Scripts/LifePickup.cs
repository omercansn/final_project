using UnityEngine;

/// <summary>
/// Objet de soin ramassable. Donne une vie supplémentaire au joueur
/// (dans la limite du maximum) quand il entre en collision avec.
/// Disparaît automatiquement après <see cref="lifetime"/> secondes.
/// </summary>
public class LifePickup : MonoBehaviour
{
    public float lifetime = 15f;

    private float _elapsed;
    private bool _collected;
    private Renderer _renderer;
    private float _bobPhase;

    private void Start()
    {
        _renderer = GetComponentInChildren<Renderer>();
        _bobPhase = Random.Range(0f, Mathf.PI * 2f);
    }

    private void Update()
    {
        if (_collected) return;

        _elapsed += Time.deltaTime;

        // Animation de flottement vertical
        float bobY = Mathf.Sin(Time.time * 2.5f + _bobPhase) * 0.15f;
        transform.localPosition = new Vector3(
            transform.localPosition.x,
            transform.localPosition.y + bobY * Time.deltaTime * 2f,
            transform.localPosition.z
        );

        // Rotation lente
        transform.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);

        // Clignotement dans les 5 dernières secondes
        if (_elapsed > lifetime - 5f && _renderer != null)
        {
            float blink = Mathf.PingPong(Time.time * 6f, 1f);
            Color c = _renderer.material.color;
            c.a = Mathf.Lerp(0.2f, 1f, blink);
            _renderer.material.color = c;
        }

        if (_elapsed >= lifetime)
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Choisit le clip de ramassage en fonction du niveau de stress DDA (sigma).
    /// σ &lt; 0.35 → low (joueur détendu), 0.35–0.65 → neutre, &gt; 0.65 → high (joueur stressé).
    /// </summary>
    private static string PickupLifeSfxName()
    {
        var meta = PddaApiClient.LastMeta;
        if (meta == null) return "pickup_life_neutre";
        if (meta.sigma < 0.35f) return "pickup_life_low";
        if (meta.sigma > 0.65f) return "pickup_life_high";
        return "pickup_life_neutre";
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_collected) return;
        if (!other.CompareTag("Player")) return;

        _collected = true;

        var gm = GameManager.Instance;
        if (gm != null && gm.LivesRemaining < gm.maxLives)
        {
            // Incrémente via la méthode publique pour éviter d'accéder au champ statique privé
            gm.AddLife();
            Debug.Log($"[LifePickup] Vie récupérée ! Vies : {gm.LivesRemaining}/{gm.maxLives}");
        }
        else
        {
            Debug.Log("[LifePickup] Déjà au maximum de vies — pickup ignoré.");
        }

        AudioManager.Play(PickupLifeSfxName());
        Destroy(gameObject);
    }
}
