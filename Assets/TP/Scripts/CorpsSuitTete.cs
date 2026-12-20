using UnityEngine;
using UnityEngine.InputSystem;

// Rôle : fait suivre le corps de l'avatar incarné sous le casque XR (position et orientation),
//        gère la calibration à la taille du joueur (touche C) et le repositionnement instantané
//        après une téléportation sans glissement.
// Séance : TP3 (incarnation d'un opérateur parmi les autres).
// Principes mobilisés : incarnation en XR, IK à trois points, corps qui suit la tête,
//                       calibration et vue subjective (TD5).
// Modifications par rapport à la version initiale :
//   - [DefaultExecutionOrder(50)] + suivi dans Update() et LateUpdate() pour que le corps
//     soit déjà placé sous la tête avant l'évaluation d'Animation Rigging (TP3 / TD5).
//   - Conservation de scaleBase pour fonctionner quelle que soit l'échelle initiale du prefab.
[DefaultExecutionOrder(50)]
public class CorpsSuitTete : MonoBehaviour
{
    [SerializeField] Transform teteCamera;          // Main Camera de l'XR Origin
    [SerializeField] Transform xrOrigin;            // racine de l'XR Origin (pour la hauteur du sol)
    [SerializeField] Transform teteOs;              // os Head de l'avatar (pour mesurer sa taille)
    [SerializeField] float decalageArriere = 0.08f; // m : léger retrait pour la vue subjective
    [SerializeField] float seuilTeleportation = 0.45f; // m : au-delà en 1 frame, téléportation instantanée
    [SerializeField] float vitesseRotation = 360f;  // °/s
    [SerializeField] Key toucheCalibration = Key.C;

    float hauteurBaseAvatar = 1.6f;
    Vector3 scaleBase = Vector3.one;

    void Awake()
    {
        scaleBase = transform.localScale;
    }

    void Start()
    {
        if (teteCamera == null && Camera.main != null)
            teteCamera = Camera.main.transform;

        if (xrOrigin == null && teteCamera != null)
            xrOrigin = teteCamera.root;

        if (teteOs != null)
        {
            float h = teteOs.position.y - transform.position.y;
            if (h > 0.5f) hauteurBaseAvatar = h;
        }

        Calibrer();
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current[toucheCalibration].wasPressedThisFrame)
            Calibrer();
        SuivreTete();
    }

    void LateUpdate()
    {
        SuivreTete();
    }

    void SuivreTete()
    {
        if (teteCamera == null) return;

        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteCamera.forward, Vector3.up);
        if (forwardPlat.sqrMagnitude < 1e-4f) forwardPlat = transform.forward;
        forwardPlat.Normalize();

        float solY = xrOrigin != null ? xrOrigin.position.y : transform.position.y;
        Vector3 cibleSol = new Vector3(teteCamera.position.x, solY, teteCamera.position.z)
                           - forwardPlat * decalageArriere;

        // Après une téléportation, le corps se replace immédiatement sous la tête sans glisser
        if ((cibleSol - transform.position).sqrMagnitude > seuilTeleportation * seuilTeleportation)
        {
            transform.position = cibleSol;
            transform.rotation = Quaternion.LookRotation(forwardPlat);
            return;
        }

        transform.position = cibleSol;
        Quaternion vise = Quaternion.LookRotation(forwardPlat);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, vise, vitesseRotation * Time.deltaTime);
    }

    /// <summary>
    /// Calibre la taille et la position de l'avatar sur celles de l'utilisateur.
    /// </summary>
    public void Calibrer()
    {
        if (teteCamera == null) return;

        float solY = xrOrigin != null ? xrOrigin.position.y : transform.position.y;
        float hauteurUtilisateur = teteCamera.position.y - solY;
        if (hauteurUtilisateur > 0.8f && hauteurBaseAvatar > 0.5f)
        {
            float facteur = Mathf.Clamp(hauteurUtilisateur / hauteurBaseAvatar, 0.7f, 1.4f);
            transform.localScale = scaleBase * facteur;
        }

        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteCamera.forward, Vector3.up);
        if (forwardPlat.sqrMagnitude < 1e-4f) forwardPlat = transform.forward;
        forwardPlat.Normalize();

        transform.position = new Vector3(teteCamera.position.x, solY, teteCamera.position.z)
                             - forwardPlat * decalageArriere;
        transform.rotation = Quaternion.LookRotation(forwardPlat);
    }
}
