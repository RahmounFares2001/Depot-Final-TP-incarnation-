using UnityEngine;
using UnityEngine.Animations.Rigging;
using TMPro;

// Rôle : à l'approche du visiteur, l'opérateur interrompt son activité, se tourne vers lui,
//        le regarde et lui parle (bulle + voix optionnelle).
// Séance : TP1 (réutilisé en TP2/TP3 quand l'opérateur est à son poste).
// Principes mobilisés : distances interpersonnelles / zone sociale de Hall (CM3),
//                       hystérésis anti-oscillation, regard par IK limité à ±60° (TD2),
//                       geste sans déplacement (TD2).
// Modifications par rapport au script fourni :
//   - Ajout de gardes null sur visiteur/bulle/texteBulle/animator.
//   - Exposition de Bulle, TexteBulle et EstEngage pour réutilisation en TP3 (CohabitationPNJ).
public class ReactionApproche : MonoBehaviour
{
    [SerializeField] float distanceEntree = 2.0f;     // m : le visiteur entre dans la zone d'interaction
    [SerializeField] float distanceSortie = 2.6f;     // m : plus grande, contre les va-et-vient
    [SerializeField] float delaiReaction = 0.4f;      // s : le temps de « remarquer » le visiteur
    [SerializeField] float vitesseRotation = 180f;    // °/s
    [SerializeField] Animator animator;
    [SerializeField] string parametreParle = "Parle"; // bool de l'Animator
    [SerializeField] Rig rigRegard;                   // Rig 1, qui ne contient que le Multi-Aim de la tête
    [SerializeField] GameObject bulle;                // Canvas en World Space au-dessus de la tête
    [SerializeField] TMP_Text texteBulle;
    [SerializeField, TextArea] string phrase = "Bonjour ! Je vérifie la nouvelle implantation des rayonnages.";
    [SerializeField] AudioSource voix;                // facultatif

    public GameObject Bulle => bulle;
    public TMP_Text TexteBulle => texteBulle;
    public Rig RigRegard => rigRegard;
    public bool EstEngage => engage;

    Transform visiteur;          // caméra de l'XR Origin
    Quaternion orientationPoste;
    float entreeZone = -1f;      // instant d'entrée dans la zone ; -1 : visiteur dehors
    bool engage;

    void OnEnable()
    {
        orientationPoste = transform.rotation;   // orientation reprise quand le visiteur s'en va
        entreeZone = -1f;
    }

    void OnDisable()
    {
        if (engage) Basculer(false);
        if (rigRegard != null) rigRegard.weight = 0f;
    }

    void Start()
    {
        if (Camera.main != null) visiteur = Camera.main.transform;
        if (animator == null) animator = GetComponent<Animator>();
        if (bulle != null) bulle.SetActive(false);
        if (rigRegard != null) rigRegard.weight = 0f;
    }

    void Update()
    {
        if (visiteur == null)
        {
            if (Camera.main != null) visiteur = Camera.main.transform;
            else return;
        }

        Vector3 versVisiteur = visiteur.position - transform.position;
        versVisiteur.y = 0f;
        float d = versVisiteur.magnitude;

        // hystérésis : on entre sous distanceEntree, on ne sort qu'au-delà de distanceSortie
        if (d < distanceEntree && entreeZone < 0f) entreeZone = Time.time;
        if (d > distanceSortie) entreeZone = -1f;

        bool doitEngager = entreeZone >= 0f && Time.time - entreeZone >= delaiReaction;
        if (doitEngager != engage) Basculer(doitEngager);

        // se tourner vers le visiteur, ou revenir à l'orientation du poste
        Quaternion vise = engage && d > 0.1f ? Quaternion.LookRotation(versVisiteur) : orientationPoste;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, vise, vitesseRotation * Time.deltaTime);

        // le regard s'installe et se retire en une demi-seconde
        if (rigRegard != null)
            rigRegard.weight = Mathf.MoveTowards(rigRegard.weight, engage ? 1f : 0f, 2f * Time.deltaTime);

        // la bulle fait face au visiteur
        if (bulle != null && bulle.activeSelf)
            bulle.transform.rotation = Quaternion.LookRotation(bulle.transform.position - visiteur.position);
    }

    void Basculer(bool versEngage)
    {
        engage = versEngage;
        if (animator != null) animator.SetBool(parametreParle, engage);
        if (bulle != null) bulle.SetActive(engage);
        if (engage)
        {
            if (texteBulle != null) texteBulle.text = phrase;
            if (voix != null) voix.Play();
        }
        else if (voix != null) voix.Stop();
    }
}
