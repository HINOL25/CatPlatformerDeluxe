using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mostek animacji (PlayerAnimatorBridge) gotowy pod przyszłe sprite-sheety i AnimatorController dla Kuro i Shiro!
///
/// JAK DZIAŁA:
/// - Jeśli na graczu NIE ma jeszcze przypisanego RuntimeAnimatorControllera (obecny etap prototypu z pojedynczym sprite'em),
///   mostek pozostaje w 100% uśpiony (zero błędów i ostrzeżeń!) i całą animację obsługuje proceduralnie PlayerJuiceVisuals.
/// - W momencie, gdy w przyszłości przeciągniesz własny AnimatorController na komponent Animator kota,
///   PlayerAnimatorBridge automatycznie wykrywa dostępne parametry i zasila je co klatkę bez żadnych zmian w kodzie:
///     * Float:   "Speed", "VelocityY", "AimCharge"
///     * Bool:    "IsGrounded", "IsWallSliding", "IsAiming", "IsDashing", "IsDowned"
///     * Trigger: "Jump", "DoubleJump", "Dash", "Hurt"
/// - Jednocześnie PlayerJuiceVisuals automatycznie wyłączy proceduralne kołysanie biegu, aby nie kolidowało z prawdziwymi klatkami!
///
/// JAK EDYTOWAĆ:
/// - Aby dodać własne animacje klatkowe Kuro/Shiro w przyszłości:
///   1) Stwórz AnimatorController z powyższymi nazwami parametrów (możesz użyć tylko tych, których potrzebujesz — brakujące są bezpiecznie pomijane!).
///   2) Przypisz AnimatorController do komponentu Animator na Player1_Kuro / Player2_Shiro. Gotowe!
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerAnimatorBridge : MonoBehaviour
{
    private static readonly int HashSpeed = Animator.StringToHash("Speed");
    private static readonly int HashVelocityY = Animator.StringToHash("VelocityY");
    private static readonly int HashAimCharge = Animator.StringToHash("AimCharge");
    private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
    private static readonly int HashIsWallSliding = Animator.StringToHash("IsWallSliding");
    private static readonly int HashIsAiming = Animator.StringToHash("IsAiming");
    private static readonly int HashIsDashing = Animator.StringToHash("IsDashing");
    private static readonly int HashIsDowned = Animator.StringToHash("IsDowned");
    private static readonly int HashJump = Animator.StringToHash("Jump");
    private static readonly int HashDoubleJump = Animator.StringToHash("DoubleJump");
    private static readonly int HashDash = Animator.StringToHash("Dash");
    private static readonly int HashHurt = Animator.StringToHash("Hurt");

    private PlayerController _controller;
    private PlayerArrowShooter _shooter;
    private PlayerVitals _vitals;
    private Animator _animator;
    private readonly HashSet<int> _availableParamHashes = new HashSet<int>();
    private RuntimeAnimatorController _cachedController;

    private void Awake()
    {
        _controller = GetComponent<PlayerController>();
        _shooter = GetComponent<PlayerArrowShooter>();
        _vitals = GetComponent<PlayerVitals>();
        _animator = GetComponent<Animator>();
        RebuildParameterCache();
    }

    private void OnEnable()
    {
        if (_controller != null)
        {
            _controller.OnJumped += HandleJumped;
            _controller.OnDashed += HandleDashed;
        }
        if (_vitals != null)
        {
            _vitals.OnDamagedFeedback += HandleDamaged;
        }
    }

    private void OnDisable()
    {
        if (_controller != null)
        {
            _controller.OnJumped -= HandleJumped;
            _controller.OnDashed -= HandleDashed;
        }
        if (_vitals != null)
        {
            _vitals.OnDamagedFeedback -= HandleDamaged;
        }
    }

    private void Update()
    {
        if (_animator == null || _animator.runtimeAnimatorController == null || _controller == null) return;

        if (_cachedController != _animator.runtimeAnimatorController)
        {
            RebuildParameterCache();
        }

        Vector2 vel = _controller.CurrentVelocity;
        SetFloatSafe(HashSpeed, Mathf.Abs(vel.x));
        SetFloatSafe(HashVelocityY, vel.y);
        SetFloatSafe(HashAimCharge, _shooter != null ? _shooter.CurrentChargeNormalized : 0f);

        SetBoolSafe(HashIsGrounded, _controller.IsGrounded);
        SetBoolSafe(HashIsWallSliding, _controller.IsWallSliding);
        SetBoolSafe(HashIsAiming, _shooter != null && _shooter.IsAiming);
        SetBoolSafe(HashIsDashing, _controller.IsDashing);
        SetBoolSafe(HashIsDowned, _vitals != null && _vitals.IsDowned);
    }

    private void HandleJumped(PlayerController.JumpKind kind)
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return;
        if (kind == PlayerController.JumpKind.Double && _availableParamHashes.Contains(HashDoubleJump))
        {
            _animator.SetTrigger(HashDoubleJump);
        }
        else
        {
            SetTriggerSafe(HashJump);
        }
    }

    private void HandleDashed(Vector2 _)
    {
        SetTriggerSafe(HashDash);
    }

    private void HandleDamaged()
    {
        SetTriggerSafe(HashHurt);
    }

    private void RebuildParameterCache()
    {
        _availableParamHashes.Clear();
        if (_animator == null || _animator.runtimeAnimatorController == null)
        {
            _cachedController = null;
            return;
        }

        _cachedController = _animator.runtimeAnimatorController;
        foreach (AnimatorControllerParameter p in _animator.parameters)
        {
            _availableParamHashes.Add(p.nameHash);
        }
    }

    private void SetFloatSafe(int hash, float value)
    {
        if (_availableParamHashes.Contains(hash)) _animator.SetFloat(hash, value);
    }

    private void SetBoolSafe(int hash, bool value)
    {
        if (_availableParamHashes.Contains(hash)) _animator.SetBool(hash, value);
    }

    private void SetTriggerSafe(int hash)
    {
        if (_animator != null && _animator.runtimeAnimatorController != null && _availableParamHashes.Contains(hash))
        {
            _animator.SetTrigger(hash);
        }
    }
}
