using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations.Rigging;

// Rôle : cycle complet de manutention : aller au carton, le saisir, le porter, le déposer,
//        recommencer tant qu'il reste des cartons, puis retourner au poste.
// Séance : TP2 (exposé à TP3 via Activite, Bloque et Agent).
// Principes mobilisés : locomotion sans glissement (Blend Tree sur Vitesse, TD3),
//                       navigation NavMesh et détection de passage bloqué (TD4),
//                       gestes calés par Animation Events (Saisie/Depot) et IK deux mains + Avatar Mask (TD2),
//                       objet rattaché au corps (CM3).
// Modifications par rapport au script fourni :
//   - Exposition de Agent et EnManutention pour la cohabitation TP3 (ralentissement / évitement).
//   - Désactivation de applyRootMotion et des Rigidbody/CharacterController conflictuels avec NavMeshAgent.
//   - Recalage des pieds au sol en LateUpdate() pour éviter l'enfoncement lié aux clips Mixamo.
//   - Réinitialisation des triggers/bools Animator au Start() et sécurité anti-blocage si un AnimationEvent manque.
[RequireComponent(typeof(NavMeshAgent))]
public class Manutentionnaire : MonoBehaviour
{
    [SerializeField] Animator animator;
    [SerializeField] Transform pointDePortage;      // enfant de l'os de la poitrine
    [SerializeField] Rig rigPortage;                // Two Bone IK des deux mains sur le carton
    [SerializeField] ReactionApproche reaction;     // séance 1, coupée pendant la manutention
    [SerializeField] string activiteAuPoste = "Je vérifie la nouvelle implantation";

    public string Activite { get; private set; }    // ce que fait l'opérateur, lu à la séance 3
    public bool Bloque { get; private set; }        // vrai quand aucun chemin n'atteint le but
    public NavMeshAgent Agent => agent;
    public bool EnManutention => tache != null;

    NavMeshAgent agent;
    Vector3 poste;
    Quaternion orientationPoste;
    Reception.Tache tache;
    Transform cartonEnMain;
    bool saisieFaite, depotFait;

    Transform hips, piedG, piedD;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (animator == null) animator = GetComponent<Animator>();
        if (animator != null && animator.isHuman)
        {
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            piedG = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            piedD = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        poste = transform.position;
        orientationPoste = transform.rotation;
        Activite = activiteAuPoste;

        // Le NavMesh Agent pilote la position : pas de root motion ni de physique qui le contredisent
        if (animator != null) animator.applyRootMotion = false;
        foreach (var rb in GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
        foreach (var cc in GetComponentsInChildren<CharacterController>()) cc.enabled = false;
    }

    void Start()
    {
        if (animator != null)
        {
            animator.ResetTrigger("Saisir");
            animator.ResetTrigger("Deposer");
            animator.SetBool("Parle", false);
            animator.SetBool("Porte", false);
            animator.SetBool("AuPoste", true);
        }
        if (agent != null && !agent.isOnNavMesh)
        {
            var filtre = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, filtre))
                agent.Warp(hit.position);
        }
        StartCoroutine(Cycle());
    }

    void Update()
    {
        if (animator != null && agent != null)
            animator.SetFloat("Vitesse", agent.velocity.magnitude, 0.1f, Time.deltaTime);
    }

    void LateUpdate()
    {
        // Empêche les clips Mixamo (Walking / Picking Up / Putting Down) d'enfoncer le bassin sous le sol
        if (hips == null || piedG == null || piedD == null) return;
        float piedMinY = Mathf.Min(piedG.position.y, piedD.position.y);
        float ciblePiedY = transform.position.y + 0.08f;
        if (piedMinY < ciblePiedY - 0.02f)
            hips.position += Vector3.up * (ciblePiedY - piedMinY);
    }

    IEnumerator Cycle()
    {
        while (true)
        {
            tache = Reception.Instance != null ? Reception.Instance.DemanderTache() : null;

            if (tache == null)
            {
                if ((transform.position - poste).sqrMagnitude > 0.25f)
                {
                    Activite = "Je retourne à mon poste";
                    yield return Aller(poste);
                    yield return Tourner(poste + orientationPoste * Vector3.forward);
                    if (animator != null) animator.SetBool("AuPoste", true);
                    if (reaction != null) reaction.enabled = true;
                }
                Activite = activiteAuPoste;
                yield return new WaitForSeconds(0.15f);
                continue;
            }

            // La réaction de la séance 1 ne doit pas tourner le corps pendant la manutention
            if (reaction != null) reaction.enabled = false;
            if (animator != null) animator.SetBool("AuPoste", false);

            Activite = "Je vais chercher un carton au quai";
            yield return Aller(tache.Carton.position);
            yield return Tourner(tache.Carton.position);

            Activite = "Je prends un carton";
            saisieFaite = false;
            if (animator != null) animator.SetTrigger("Saisir");
            float tSaisie = Time.time + 4f;
            yield return new WaitUntil(() => saisieFaite || Time.time >= tSaisie); // événement « Saisie » du clip
            if (!saisieFaite) Saisie();
            yield return new WaitForSeconds(0.35f);

            Activite = $"Je porte un carton vers {tache.Emplacement.name}";
            if (animator != null) animator.SetBool("Porte", true);
            yield return Aller(tache.Emplacement.position);
            yield return Tourner(tache.Emplacement.position);

            Activite = "Je dépose le carton";
            depotFait = false;
            if (animator != null) animator.SetTrigger("Deposer");
            float tDepot = Time.time + 4f;
            yield return new WaitUntil(() => depotFait || Time.time >= tDepot);   // événement « Depot » du clip
            if (!depotFait) Depot();
            if (animator != null) animator.SetBool("Porte", false);
            yield return new WaitForSeconds(0.35f);
        }
    }

    // Aller au point du NavMesh le plus proche du but ; attendre tant que le passage est bloqué
    IEnumerator Aller(Vector3 but)
    {
        var filtre = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 3f, filtre))
            agent.Warp(startHit.position);

        if (!NavMesh.SamplePosition(but, out NavMeshHit hit, 3f, filtre))
        {
            Debug.LogWarning($"{name} : aucun point du NavMesh près de {but}");
            yield break;
        }
        agent.updatePosition = true;
        agent.updateRotation = true;
        agent.isStopped = false;
        agent.SetDestination(hit.position);
        bool logBloque = false;
        while (true)
        {
            if (agent.pathPending) { yield return null; continue; }

            Bloque = !agent.isOnNavMesh || agent.pathStatus != NavMeshPathStatus.PathComplete;
            if (Bloque)
            {
                if (!logBloque)
                {
                    Debug.LogWarning($"{name} : chemin bloqué vers {but} (status={agent.pathStatus}, onNavMesh={agent.isOnNavMesh})");
                    logBloque = true;
                }
                agent.isStopped = true;
                yield return new WaitForSeconds(0.5f);
                agent.isStopped = false;
                agent.SetDestination(hit.position);
                continue;
            }

            if (agent.hasPath && agent.remainingDistance <= agent.stoppingDistance) break;
            yield return null;
        }
        Bloque = false;
    }

    IEnumerator Tourner(Vector3 cible)
    {
        Vector3 dir = cible - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) yield break;

        Quaternion vise = Quaternion.LookRotation(dir);
        agent.updateRotation = false;
        while (Quaternion.Angle(transform.rotation, vise) > 3f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, vise, 240f * Time.deltaTime);
            yield return null;
        }
        agent.updateRotation = true;
    }

    // Événement d'animation « Saisie » : les mains touchent le carton
    public void Saisie()
    {
        if (tache != null && tache.Carton != null)
        {
            cartonEnMain = tache.Carton;
            cartonEnMain.SetParent(pointDePortage, true);
            StartCoroutine(Caler(cartonEnMain));
            if (rigPortage != null) rigPortage.weight = 1f;
        }
        saisieFaite = true;
    }

    // Événement d'animation « Depot » : le carton touche son emplacement
    public void Depot()
    {
        if (cartonEnMain != null && tache != null && tache.Emplacement != null)
        {
            cartonEnMain.SetParent(tache.Emplacement, true);
            StartCoroutine(Caler(cartonEnMain));
            cartonEnMain = null;
        }
        if (rigPortage != null) rigPortage.weight = 0f;
        depotFait = true;
    }

    // Amener l'objet en douceur à l'origine de son nouveau parent
    IEnumerator Caler(Transform objet, float duree = 0.4f)
    {
        if (objet == null) yield break;
        Vector3 p0 = objet.localPosition;
        Quaternion r0 = objet.localRotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / duree)
        {
            objet.localPosition = Vector3.Lerp(p0, Vector3.zero, t);
            objet.localRotation = Quaternion.Slerp(r0, Quaternion.identity, t);
            yield return null;
        }
        objet.localPosition = Vector3.zero;
        objet.localRotation = Quaternion.identity;
    }
}
