
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
public class PistolWeaponController : NetworkBehaviour
{
    [Header("Pistol")]
    [SerializeField] private GameObject pistolVisual;
    [SerializeField] private Key equipKey = Key.Digit1;

    [Header("Energy Shot")]
    [SerializeField] private int damage = 25;
    [SerializeField] private float shotCooldown = 0.6f;
    [SerializeField] private float maximumRange = 30f;

    [Header("Shooting Effects")]
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private GameObject muzzleFlashPrefab;
    [SerializeField] private GameObject hitEffectPrefab;

    [Header("References")]
    [SerializeField] private Camera playerCamera;

    private NetworkVariable<bool> isEquipped =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private GameObject reticle;

    private float nextLocalShotTime;
    private float nextServerShotTime;

    private bool equipRequestPending;

    public bool IsEquipped => isEquipped.Value;

    private void Awake()
    {
        if (pistolVisual != null)
            pistolVisual.SetActive(false);
    }

    public override void OnNetworkSpawn()
    {
        isEquipped.OnValueChanged += OnEquippedChanged;

        if (IsOwner)
        {
            if (playerCamera == null)
                playerCamera = Camera.main;

            reticle = GameObject.Find("Reticle");
        }

        UpdatePistolVisibility(isEquipped.Value);
        UpdateReticleVisibility();
    }

    public override void OnNetworkDespawn()
    {
        isEquipped.OnValueChanged -= OnEquippedChanged;

        if (IsOwner && reticle != null)
            reticle.SetActive(false);
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner)
            return;

        HandleEquipInput();
        HandleShootingInput();
    }

    private void HandleEquipInput()
    {
        if (Keyboard.current == null)
            return;

        if (!Keyboard.current[equipKey].wasPressedThisFrame)
            return;

        if (equipRequestPending)
            return;

        equipRequestPending = true;

        RequestEquipServerRpc(!IsEquipped);
    }

    private void HandleShootingInput()
    {
        if (!IsEquipped || Mouse.current == null)
            return;

        if (!Mouse.current.leftButton.wasPressedThisFrame)
            return;

        if (Time.time < nextLocalShotTime)
            return;

        if (playerCamera == null)
        {
            playerCamera = Camera.main;

            if (playerCamera == null)
                return;
        }

        nextLocalShotTime = Time.time + shotCooldown;

        RequestEnergyShotServerRpc(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );
    }

    [ServerRpc]
    private void RequestEquipServerRpc(bool equip)
    {
        isEquipped.Value = equip;
    }

    [ServerRpc]
    private void RequestEnergyShotServerRpc(
        Vector3 cameraPosition,
        Vector3 cameraDirection)
    {
        if (!IsServer || !isEquipped.Value)
            return;

        if (Time.time < nextServerShotTime)
            return;

        if (Vector3.Distance(cameraPosition, transform.position) > 10f)
            return;

        if (cameraDirection.sqrMagnitude < 0.9f ||
            cameraDirection.sqrMagnitude > 1.1f)
            return;

        nextServerShotTime = Time.time + shotCooldown;

        // Show the muzzle effect to every connected player.
        if (muzzlePoint != null)
        {
            PlayMuzzleFlashClientRpc(
                muzzlePoint.position,
                muzzlePoint.rotation
            );
        }

        ProcessEnergyShot(
            cameraPosition,
            cameraDirection.normalized
        );
    }

    private void ProcessEnergyShot(
        Vector3 origin,
        Vector3 direction)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            direction,
            maximumRange,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        foreach (RaycastHit hit in hits)
        {
            // Ignore the shooter's own character.
            if (hit.transform.IsChildOf(transform))
                continue;

            // Display an impact effect at the first object hit.
            PlayHitEffectClientRpc(
                hit.point,
                Quaternion.LookRotation(hit.normal)
            );

            EnemyHealth enemy =
                hit.collider.GetComponentInParent<EnemyHealth>();

            if (enemy != null && !enemy.IsDead)
            {
                enemy.TakeDamage(damage, gameObject);

                Debug.Log(
                    $"Energy shot hit {enemy.name} for {damage} damage."
                );
            }

            // The first object blocks the shot.
            break;
        }
    }

    [ClientRpc]
    private void PlayMuzzleFlashClientRpc(
        Vector3 position,
        Quaternion rotation)
    {
        if (muzzleFlashPrefab == null)
            return;

        SpawnEffect(muzzleFlashPrefab, position, rotation);
    }

    [ClientRpc]
    private void PlayHitEffectClientRpc(
        Vector3 position,
        Quaternion rotation)
    {
        if (hitEffectPrefab == null)
            return;

        SpawnEffect(hitEffectPrefab, position, rotation);
    }

    private void SpawnEffect(
        GameObject effectPrefab,
        Vector3 position,
        Quaternion rotation)
    {
        GameObject effect = Instantiate(
            effectPrefab,
            position,
            rotation
        );

        // Automatically clean up the effect after its particles finish.
        ParticleSystem[] particleSystems =
            effect.GetComponentsInChildren<ParticleSystem>();

        float longestDuration = 0f;

        foreach (ParticleSystem particle in particleSystems)
        {
            var main = particle.main;

            float duration =
                main.duration + main.startLifetime.constantMax;

            longestDuration = Mathf.Max(
                longestDuration,
                duration
            );
        }

        Destroy(
            effect,
            Mathf.Max(longestDuration + 0.5f, 2f)
        );
    }

    private void OnEquippedChanged(bool previous, bool current)
    {
        equipRequestPending = false;

        UpdatePistolVisibility(current);
        UpdateReticleVisibility();
    }

    private void UpdatePistolVisibility(bool visible)
    {
        if (pistolVisual != null)
            pistolVisual.SetActive(visible);
    }

    private void UpdateReticleVisibility()
    {
        if (!IsOwner || reticle == null)
            return;

        reticle.SetActive(IsEquipped);
    }
}
