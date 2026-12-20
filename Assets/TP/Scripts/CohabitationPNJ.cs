using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations.Rigging;
using TMPro;

// Rôle : adapte le comportement des PNJ opérateurs à la présence du visiteur incarné :
//        1) annonce de l'activité quand le visiteur regarde l'opérateur (< 4 m),
//        2) demande de passage si aucun chemin n'existe (< 2 m) puis remerciement,
//        3) contournement avec ralentissement (< 1,2 m) et avertissement verbal.
// Séance : TP3.
// Principes mobilisés : perception bornée par cône de vision et Linecast (CM4),
//                       distances interpersonnelles et regard (CM3),
//                       navigation NavMesh avec obstacle mobile et chemin partiel (TD4).
[RequireComponent(typeof(Manutentionnaire))]
public class CohabitationPNJ : MonoBehaviour
{
    [Header("Références")]
    [SerializeField] Manutentionnaire manutentionnaire;
    [SerializeField] ReactionApproche reaction;
    [SerializeField] Transform teteOperateur;
    [SerializeField] Rig rigRegard;
    [SerializeField] GameObject bulle;
    [SerializeField] TMP_Text texteBulle;
    [SerializeField] AudioSource voix;

    [Header("Perception & Distances")]
    [SerializeField] LayerMask calquesDecor = ~0; // exclure le calque de l'avatar du visiteur
    [SerializeField] float distanceAnnonce = 4.0f;
    [SerializeField] float distanceDemandePassage = 2.0f;
    [SerializeField] float distanceRalentissement = 1.2f;
    [SerializeField] float facteurRalentissement = 0.5f;
    [SerializeField] float dureeMerci = 1.5f;
    [SerializeField] float dureeRegardAnnonce = 1.5f;

    Transform visiteur;
    NavMeshAgent agent;
    float vitesseBase = -1f;
    bool aDemandePassage;
    float finMerci = -1f;
    float finRegardAnnonce = -1f;

    void Start()
    {
        if (manutentionnaire == null) manutentionnaire = GetComponent<Manutentionnaire>();
        if (reaction == null) reaction = GetComponent<ReactionApproche>();
        if (manutentionnaire != null) agent = manutentionnaire.Agent;
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (agent != null) vitesseBase = agent.speed;

        if (reaction != null)
        {
            if (bulle == null) bulle = reaction.Bulle;
            if (texteBulle == null) texteBulle = reaction.TexteBulle;
            if (rigRegard == null) rigRegard = reaction.RigRegard;
        }

        if (teteOperateur == null)
        {
            Animator anim = GetComponent<Animator>();
            if (anim != null && anim.isHuman)
                teteOperateur = anim.GetBoneTransform(HumanBodyBones.Head);
            if (teteOperateur == null)
                teteOperateur = transform;
        }

        if (Camera.main != null) visiteur = Camera.main.transform;
    }

    void Update()
    {
        if (visiteur == null)
        {
            if (Camera.main != null) visiteur = Camera.main.transform;
            else return;
        }

        // Quand l'opérateur est au poste et géré par ReactionApproche (TP1), on ne le perturbe pas
        if (manutentionnaire == null || (!manutentionnaire.EnManutention && reaction != null && reaction.enabled))
        {
            RestaurerVitesse();
            aDemandePassage = false;
            return;
        }

        Vector3 versVisiteur = visiteur.position - transform.position;
        versVisiteur.y = 0f;
        float dist = versVisiteur.magnitude;

        string message = null;
        bool doitRegarder = false;

        // 2) Demander le passage si bloqué et visiteur à moins de 2 m
        if (manutentionnaire.Bloque && dist < distanceDemandePassage)
        {
            aDemandePassage = true;
            message = "Pouvez-vous vous décaler ?";
            doitRegarder = true;
            RestaurerVitesse();
        }
        else
        {
            if (aDemandePassage && !manutentionnaire.Bloque)
            {
                aDemandePassage = false;
                finMerci = Time.time + dureeMerci;
            }

            if (Time.time < finMerci)
            {
                message = "Merci !";
                RestaurerVitesse();
            }
            // 3) Contourner : un chemin existe, l'opérateur ralentit à moins de 1,2 m et prévient
            else if (!manutentionnaire.Bloque && dist < distanceRalentissement)
            {
                if (agent != null && vitesseBase > 0f)
                    agent.speed = vitesseBase * facteurRalentissement;
                message = "Je passe derrière vous.";
            }
            else
            {
                RestaurerVitesse();

                // 1) Annoncer ce qu'il fait : visiteur regarde (< 4 m) et opérateur le voit
                if (dist < distanceAnnonce && VoitLeVisiteur(visiteur) && EstRegarde(visiteur))
                {
                    message = manutentionnaire.Activite;
                    finRegardAnnonce = Time.time + dureeRegardAnnonce;
                }
            }
        }

        if (Time.time < finRegardAnnonce) doitRegarder = true;

        // Mise à jour de la bulle (partagée avec la séance 1)
        if (bulle != null)
        {
            bool afficher = !string.IsNullOrEmpty(message);
            if (bulle.activeSelf != afficher)
            {
                bulle.SetActive(afficher);
                if (afficher && voix != null && !voix.isPlaying) voix.Play();
            }
            if (afficher)
            {
                if (texteBulle != null) texteBulle.text = message;
                bulle.transform.rotation = Quaternion.LookRotation(bulle.transform.position - visiteur.position);
            }
        }

        // Regard bref vers le visiteur pendant l'annonce ou la demande de passage
        if (rigRegard != null)
            rigRegard.weight = Mathf.MoveTowards(rigRegard.weight, doitRegarder ? 1f : 0f, 2f * Time.deltaTime);
    }

    void RestaurerVitesse()
    {
        if (agent != null && vitesseBase > 0f && !Mathf.Approximately(agent.speed, vitesseBase))
            agent.speed = vitesseBase;
    }

    // L'opérateur voit-il le visiteur ? Champ de 120°, moins de 6 m, rien entre eux.
    bool VoitLeVisiteur(Transform v)
    {
        Vector3 vers = v.position - teteOperateur.position;
        if (vers.magnitude > 6f) return false;
        if (Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(vers, Vector3.up)) > 60f) return false;
        return !Physics.Linecast(teteOperateur.position, v.position, calquesDecor);
    }

    // Le visiteur regarde-t-il l'opérateur ? Moins de 15° entre son regard et la direction de l'opérateur.
    bool EstRegarde(Transform v) =>
        Vector3.Angle(v.forward, teteOperateur.position - v.position) < 15f;
}
