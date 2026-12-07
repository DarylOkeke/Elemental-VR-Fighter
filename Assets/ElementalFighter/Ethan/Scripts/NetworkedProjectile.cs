using Photon.Pun;
using UnityEngine;

/// Fireball prefab (Resources): PhotonView, PhotonTransformView, trigger Collider, Rigidbody (kinematic), this script.
/// The shooter owns and moves it; hits are resolved on the shooter's client.
public class NetworkedProjectile : MonoBehaviourPun
{
    [SerializeField] float speed = 12f, lifetime = 4f, damage = 20f;
    float dieAt;

    void Start() { dieAt = Time.time + lifetime; }

    void Update()
    {
        if (!photonView.IsMine) return;
        transform.position += transform.forward * speed * Time.deltaTime;
        if (Time.time > dieAt) PhotonNetwork.Destroy(gameObject);
    }

    void OnTriggerEnter(Collider other)
    {
        if (!photonView.IsMine) return;
        var target = other.GetComponentInParent<PlayerStats>();
        if (target != null)
        {
            bool enemy = RoleManager.GetTeam(target.photonView.Owner) != RoleManager.GetTeam(photonView.Owner);
            if (!enemy) return;                       // pass through teammates (and ourselves)
            target.Damage(damage);
            PhotonNetwork.Destroy(gameObject);
        }
        else if (!other.isTrigger)
        {
            PhotonNetwork.Destroy(gameObject);        // hit the world
        }
    }
}
