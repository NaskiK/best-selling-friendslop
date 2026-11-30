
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

        // Validate the supplied camera position and direction.
        if (Vector3.Distance(cameraPosition, transform.position) > 10f)
            return;

        if (cameraDirection.sqrMagnitude < 0.9f ||
            cameraDirection.sqrMagnitude > 1.1f)
            return;

        nextServerShotTime = Time.time + shotCooldown;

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

            // The first object hit blocks the shot.
            EnemyHealth enemy =
                hit.collider.GetComponentInParent<EnemyHealth>();

            if (enemy != null && !enemy.IsDead)
            {
                enemy.TakeDamage(damage, gameObject);

                Debug.Log(
                    $"Energy shot hit {enemy.name} for {damage} damage."
                );
            }

            break;
        }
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
