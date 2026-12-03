using UnityEngine;
using System.Collections.Generic;
using NeoSurvive.Buff;
using NeoSurvive.Weapon;

public static class HitFeedbackService
{
  private const float EnemyShakeCooldown = 0.08f;
  private static float nextEnemyShakeTime;

  public static void Play(Character target, float damage)
  {
    if (target == null || damage <= 0f)
      return;

    if (target is Player)
    {
      float playerMaximumHealth = target.MaxHP != null ? Mathf.Max(1f, target.MaxHP.GetValue()) : 1f;
      float playerCurrentHealth = target.CurrentHP != null ? target.CurrentHP.CurrentValue : playerMaximumHealth;
      PlayerHealthVisualState state = PlayerHealthVisualStateUtility.Evaluate(playerCurrentHealth, playerMaximumHealth);
      float playerDamageRatio = damage / playerMaximumHealth;
      PlayerDamageFeedback.Play(target, state, playerDamageRatio);
      PlayerHealthVisualStateUtility.GetPlayerHitShake(state, out float shakeDuration, out float shakeMagnitude);
      if (CameraController.Instance != null)
        CameraController.Instance.Shake(shakeDuration, shakeMagnitude);
      return;
    }

    if (CameraController.Instance == null)
      return;

    float maximumHealth = target.MaxHP != null ? Mathf.Max(1f, target.MaxHP.GetValue()) : 1f;
    float damageRatio = damage / maximumHealth;
    if (damageRatio < 0.12f || Time.unscaledTime < nextEnemyShakeTime)
      return;

    nextEnemyShakeTime = Time.unscaledTime + EnemyShakeCooldown;
    float magnitude = Mathf.Lerp(0.025f, 0.065f, Mathf.InverseLerp(0.12f, 0.4f, damageRatio));
    CameraController.Instance.Shake(0.07f, magnitude);
  }
}

// Character 클래스는 플레이어와 적 등 모든 캐릭터의 기반이 되는 추상 클래스입니다.
// MonoBehaviour를 상속받아 유니티 게임 오브젝트에 컴포넌트로 붙일 수 있습니다.
public abstract class Character : MonoBehaviour
{
  // 캐릭터의 체력 능력치입니다. Stat 클래스를 사용합니다.
  // 인스펙터에서 값을 설정할 수 있도록 직렬화합니다.
  [SerializeField]
  protected Stat currentHP;

  // 외부에서 체력 스탯을 참조할 수 있도록 하는 프로퍼티입니다. (읽기 전용)
  public Stat CurrentHP => currentHP;

  // 캐릭터의 최대 체력을 나타내는 변수입니다. 인스펙터에서 설정할 수 있습니다.
  [SerializeField]
  protected Stat maxHP;
  public Stat MaxHP => maxHP;

  private StatusFlags _baseFlags; // (추가)
  private int _nullWeaponWarnCount = 0;
  private const int NULL_WEAPON_WARN_LIMIT = 5;
  private WeaponBase _lastSourceWeapon;
  private float _lastDamageAmount;

  protected virtual void Awake()
  {

    _baseFlags = GetComponent<StatusFlags>(); // (추가)
    if (_baseFlags == null) _baseFlags = gameObject.AddComponent<StatusFlags>(); // (추가)
    EnsureHpInitialized(refillToMax: true);

  }

  // 캐릭터의 사망 여부
  public bool IsDead { get; protected set; } = false;

  public virtual void TakeDamage(float amount)
  {
    TakeDamage(amount, null);
  }

  public virtual void TakeDamage(float amount, WeaponBase sourceWeapon)
  {
    if (IsDead) return;
    EnsureHpInitialized(refillToMax: false);

    // 26-10-21 Xabuna: 추가 피해는 대상의 증폭을 다시 계산하되 무기 보너스는 한 번만 적용합니다.
    float rawDamage = amount;
    float hpBefore = currentHP.CurrentValue;
    MarkedTarget mark = GetComponent<MarkedTarget>();
    if (mark != null)
    {
      amount = mark.ApplyHackerWeaponDamageBonus(amount, sourceWeapon);
    }

    if (sourceWeapon != null && Player.Instance != null)
    {
      if (Player.Instance.HasTrait("critical_breakthrough"))
      {
        amount *= Player.Instance.GetCriticalBreakthroughMultiplier();
      }

      if (Player.Instance.HasTrait("virus_development") && HasAnyActiveBuffs())
      {
        amount *= Player.Instance.GetVirusDevelopmentMultiplier();
      }
    }

    _lastSourceWeapon = sourceWeapon;
    // 연쇄 피해에는 원래 값을 보관해 다음 대상에서 런 특성 배율이 중복되지 않게 합니다.
    _lastDamageAmount = amount;

    if (RunTraitTarget.IsCombatant(this) && sourceWeapon != null && RunTraitManager.Instance != null)
    {
      amount *= RunTraitManager.Instance.GetWeaponDamageMultiplier(sourceWeapon);
    }

    // 무기별 대미지 통계 기록
    if (sourceWeapon != null && WeaponDamageStats.Instance != null)
    {
      WeaponDamageStats.Instance.RecordDamage(sourceWeapon, amount);
    }
    else if (sourceWeapon == null && _nullWeaponWarnCount < NULL_WEAPON_WARN_LIMIT)
    {
      _nullWeaponWarnCount++;
      Debug.LogWarning($"[무기 통계 누락 {_nullWeaponWarnCount}/{NULL_WEAPON_WARN_LIMIT}] {gameObject.name}이(가) sourceWeapon=null로 피해를 받음. 대미지={amount:F1}. 투사체나 무기 스크립트의 SetSourceWeapon/GetComponentInParent<WeaponSource>() 를 확인하세요.");
    }

    // (추가) 받는 피해 배율(데미지 2배 디버프 등) 적용
    if (_baseFlags == null) _baseFlags = GetComponent<StatusFlags>(); // (추가)
    if (_baseFlags != null) amount *= _baseFlags.incomingDamageMul;   // (추가)

    if (RunTraitTarget.IsCombatant(this))
      amount *= GetComponent<RunTraitAmplificationReceiver>()?.TransferredMultiplier(sourceWeapon) ?? 1f;
    if (this is Player)
      amount = GetComponent<RunTraitShield>()?.Absorb(amount) ?? amount;

    currentHP.CurrentValue -= amount;

    if (RunTraitTarget.IsCombatant(this))
      RunTraitSpecialRuntime.OnDamage(this, sourceWeapon, rawDamage,
        Mathf.Min(hpBefore, Mathf.Max(0f, amount)), currentHP.CurrentValue <= 0f);

    if (amount > 0f)
    {
      PlayHitSound();
    }

    // 데미지 텍스트 표시
    if (!(this is Player) && UIManager.Instance != null)
    {
      UIManager.Instance.ShowDamageText(transform.position, amount);
    }

    // SpriteHitFlash 컴포넌트가 있을 때만 피격 점멸 (적 프리팹 등)
    GetComponent<SpriteHitFlash>()?.PlayFlash();
    HitFeedbackService.Play(this, amount);

    if (currentHP.CurrentValue <= 0)
    {
      currentHP.CurrentValue = 0;
      Die();
    }
  }

  /// <summary>
  /// 캐릭터 체력을 회복합니다.
  /// </summary>
  public void Heal(float amount)
  {
    if (IsDead) return;
    EnsureHpInitialized(refillToMax: false);
    currentHP.CurrentValue = Mathf.Min(currentHP.CurrentValue + amount, maxHP.GetValue());

    Debug.Log($"[Player] 체력 회복: +{amount} | 현재 HP: {currentHP.CurrentValue}/{maxHP.GetValue()}");
  }
  // 캐릭터가 죽었을 때 호출되는 가상 메서드입니다.
  protected virtual void Die()
  {
    if (IsDead) return;
    // 표식 후 오버레이를 획득해도 전이에는 처치 순간의 증폭 수치를 사용합니다.
    if (RunTraitTarget.IsCombatant(this)) GetComponent<MarkedTarget>()?.RefreshTransferMetadata();
    IsDead = true;

    if (RunTraitTarget.IsCombatant(this))
      GetComponent<RunTraitAmplificationReceiver>()?.OnKilled();

    TryTriggerChainDischarge();
  }

  protected bool HasAnyActiveBuffs()
  {
    BuffHandler buffHandler = GetComponent<BuffHandler>();
    RunTraitSlowReceiver slow = GetComponent<RunTraitSlowReceiver>();
    return (buffHandler != null && buffHandler.HasAnyActiveBuffs()) || (slow != null && slow.IsActive);
  }

  private void TryTriggerChainDischarge()
  {
    if (_lastSourceWeapon == null)
      return;

    if (Player.Instance == null || !Player.Instance.HasTrait("chain_discharge"))
      return;

    if (Random.value > 0.30f)
      return;

    Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, 4f);
    Character nearest = null;
    float nearestDistance = float.MaxValue;

    foreach (Collider2D hit in hits)
    {
      if (hit == null || hit.gameObject == gameObject)
        continue;

      if (!hit.CompareTag("Enemy"))
        continue;

      Character target = hit.GetComponentInParent<Character>();
      if (target == null || target == this || target.IsDead)
        continue;

      float distance = Vector2.Distance(transform.position, target.transform.position);
      if (distance < nearestDistance)
      {
        nearestDistance = distance;
        nearest = target;
      }
    }

    if (nearest != null)
    {
      nearest.TakeDamage(Mathf.Max(1f, _lastDamageAmount), _lastSourceWeapon);
    }
  }

  private void PlayHitSound()
  {
    if (SoundManager.Instance == null)
      return;

    if (this is Player)
    {
      SoundManager.Instance.PlayPlayerHit();
      return;
    }

    if (this is Enemy)
    {
      SoundManager.Instance.PlayEnemyHit();
    }
  }

  /// <summary>
  /// 캐릭터를 부활시킵니다.
  /// </summary>
  public virtual void Revive(float healthRatio = 1.0f)
  {
    IsDead = false;
    EnsureHpInitialized(refillToMax: false);
    currentHP.CurrentValue = maxHP.GetValue() * healthRatio;
    Debug.Log($"{gameObject.name}이(가) 부활했습니다.");
  }

  /// <summary>
  /// currentHP를 maxHP 기준으로 안전하게 초기화/동기화합니다.
  /// </summary>
  protected void EnsureHpInitialized(bool refillToMax)
  {
    // maxHP가 비어있으면 최소 기본값으로 생성
    if (maxHP == null)
      maxHP = new Stat(1f);

    float maxValue = Mathf.Max(1f, maxHP.GetValue());

    // currentHP가 비어있으면 maxHP를 기준으로 생성
    if (currentHP == null)
      currentHP = new Stat(maxValue, maxValue);

    // 현재 체력을 즉시 최대치와 동기화해야 하는 시점(스폰/초기화)
    if (refillToMax)
    {
      currentHP.BaseValue = maxValue;
      currentHP.CurrentValue = maxValue;
      return;
    }

    // 기존 값이 유효하면 유지하되 범위 보정
    if (currentHP.BaseValue <= 0f)
      currentHP.BaseValue = maxValue;

    currentHP.CurrentValue = Mathf.Clamp(currentHP.CurrentValue, 0f, maxValue);
  }
}
