using System.Collections;
using UnityEngine;
using NeoSurvive.Characters;
using NeoSurvive.Weapon;
using NeoSurvive.Buff;
using NeoSurvive.Exp; // (추가)
using NeoSurvive.Balancing.Player; // 경험치CSV

public enum PlayerClassType
{
  Cyborg,
  Hacker
}

// Player 클래스는 플레이어 캐릭터를 나타냅니다.
// Character 클래스를 상속받아 캐릭터의 기본 기능을 모두 가집니다.
public class Player : Character
{
  public static Player Instance { get; private set; }

  /// <summary>플레이어 사망이 확정되면 발생합니다. 사망 클립이 있으면 재생이 끝난 뒤 오브젝트를 제거합니다.</summary>
  public static event System.Action OnPlayerDied;

  #region Variables

  #region Stats
  [Header("스탯")]

  // 플레이어의 경험치를 저장하는 변수입니다.
  [SerializeField]
  private float experience = 0;
  public float Experience => experience;

  // 다음 레벨업에 필요한 경험치
  [Header("Level Up Settings (CSV)")]
  [SerializeField] private int fallbackRequiredExpForNextLevel = 125;
  [SerializeField] private int fallbackMaxLevel = 30;

  [Header("Level Up VFX")]
  [SerializeField] private GameObject levelUpVfxPrefab;
  [SerializeField, Min(0.1f)] private float levelUpVfxLifetime = 1.45f;
  [SerializeField, Min(0.01f)] private float levelUpVfxScale = 0.8f;
  [SerializeField] private Vector2 levelUpVfxOffset = Vector2.zero;
  private GameObject activeLevelUpVfx;

  public int RequiredExpForNextLevel
  {
    get
    {
      return PlayerExpLoader.GetRequiredExp(level, fallbackRequiredExpForNextLevel);
    }
  }

  public int MaxLevel
  {
    get
    {
      return PlayerExpLoader.GetMaxLevel(fallbackMaxLevel);
    }
  }

  public bool IsMaxLevel => level >= MaxLevel;

  // 플레이어의 레벨을 저장하는 변수입니다.
  [SerializeField]
  private int level = 1;
  // 외부에서 레벨을 읽을 수 있는 프로퍼티입니다. (읽기 전용)
  public int Level => level;

  [Header("스탯 설정")]
  // 공격력
  [SerializeField]
  private Stat attackDamage = new Stat(10f);
  // 공격 범위
  [SerializeField]
  private Stat attackRange = new Stat(3f);
  // 공격 속도 (1.0 = 100%)
  [SerializeField]
  private Stat attackSpeed = new Stat(1.0f);

  [SerializeField]
  private Stat moveSpeed = new Stat(5f); // PlayerController가 참조할 이동 속도 Stat
  public float CurrentMoveSpeed => moveSpeed.GetValue(); // PlayerController가 최종 이동 속도를 가져갈 프로퍼티

  #endregion

  #region Events

  public static event System.Action<float, float> OnExpChanged; // (current, max)
  public static event System.Action<int> OnLevelUp; // (new level)

  // 사이코 잠식도 변경 이벤트 (현재 값, 최대 값)
  public static event System.Action<float, float> OnPsychoCorruptionChanged; // (current, max)
  public static event System.Action OnBerserkStarted; // 폭주 시작
  public static event System.Action OnBerserkEnded; // 폭주 종료


  #endregion

  #region Cyber Psycho & Neural Link

  [Header("사이코 잠식도 (과부하) 시스템")]
  [SerializeField]
  [Range(0f, 100f)]
  [Tooltip("현재 사이코 잠식도 (0~100%)")]
  private float psychoCorruption = 0f;

  [SerializeField]
  [Min(0.1f)]
  [Tooltip("사이코 잠식도 100% 도달 시 광분 상태가 유지되는 시간 (초)")]
  private float berserkDuration = 5f;

  // 사이코 잠식도 관련 프로퍼티
  public float PsychoCorruption => psychoCorruption;
  public bool IsBerserk { get; private set; } = false;

  // 사이코 잠식도 효과 적용 여부
  private bool has30PercentEffect = false;
  private bool has60PercentEffect = false;
  private bool has100PercentEffect = false;
  private const float BerserkWarningDuration = 3f;
  private Coroutine berserkWarningRoutine;

  // 원래 스탯 값 저장 (효과 제거 시 복원용)
  private float originalMoveSpeedPercent = 0f;
  private float originalAttackSpeedPercent = 0f;
  private float originalDamagePercent = 0f;

  // 시작 시 특성 보너스 저장 (재초기화 시 중복 적용 방지용)
  private float appliedTraitMoveSpeedPercent = 0f;
  private float appliedTraitAttackSpeedPercent = 0f;
  private float appliedTraitDamagePercent = 0f;
  private float appliedTraitAttackRangePercent = 0f;

  [Header("신경 링크 (Neural Link) 시스템")]
  [SerializeField]
  [Range(0f, 100f)]
  [Tooltip("현재 신경링크 게이지 (0~100%)")]
  private float neuralLinkGauge = 0f;

  // 신경링크 게이지 변경 이벤트 (현재 값, 최대 값)
  public static event System.Action<float, float> OnNeuralLinkGaugeChanged;

  // 신경링크 발동 이벤트
  public static event System.Action<CharacterType> OnNeuralLinkActivated;

  // 신경링크 관련 프로퍼티
  public float NeuralLinkGauge => neuralLinkGauge;

  #endregion

  #region Character Type & StatusFlags
  // 현재 선택된 캐릭터 타입
  [Header("플레이어 클래스 설정")]
  [SerializeField]
  [Tooltip("이 플레이어가 어떤 클래스인지 설정")]
  private CharacterType characterType = CharacterType.Hacker;
  public CharacterType CharacterType => characterType;

  private StatusFlags _playerFlags; // (추가)

  // (추가) 다른 스크립트들이 쉽게 참조하도록
  public StatusFlags Status => _playerFlags != null
   ? _playerFlags
   : (_playerFlags = GetComponent<StatusFlags>() ?? gameObject.AddComponent<StatusFlags>()); // (추가)

  public bool CanMove => !Status.moveBlocked;   // (추가)
  public bool CanAttack => !Status.attackBlocked; // (추가)

  // (추가) "받는 피해 배율"을 적용해주는 헬퍼 (실제 데미지 계산 위치에서 이걸 써주면 됨)
  public float ApplyIncomingDamage(float damage) => damage * Status.incomingDamageMul; // (추가)

  // (추가) StatusFlags 배율을 Stat에 반영하기 위한 캐시
  private float lastMoveSpeedMul = 1f;      // (추가)
  private float lastOutgoingDamageMul = 1f; // (추가)

  #endregion

  #endregion

  protected override void Awake()
  {
    if (Instance == null)
    {
      Instance = this;
    }
    else if (Instance != this)
    {
      Destroy(gameObject);
      return;
    }

    base.Awake();
  }

  // (추가) StatusFlags의 배율을 Stat 퍼센트 모디파이어로 적용/해제(델타 방식)
  private void SyncBuffMultipliersToStats() // (추가)
  {
    // StatusFlags 없으면 붙이고 진행
    var f = Status;

    // 1) 이동속도 배율(moveSpeedMul) -> moveSpeed Stat percent modifier로 반영
    if (!Mathf.Approximately(f.moveSpeedMul, lastMoveSpeedMul))
    {
      // Stat의 AddPercentModifier는 "0.25f = +25%" 방식이므로
      // 배율 1.2 -> +0.2, 0.7 -> -0.3 이 되도록 변환해서 "델타"만큼 추가
      float newPercent = f.moveSpeedMul - 1f;
      float oldPercent = lastMoveSpeedMul - 1f;
      float delta = newPercent - oldPercent;

      moveSpeed.AddPercentModifier(delta);
      lastMoveSpeedMul = f.moveSpeedMul;
    }

    // 2) 가하는 데미지 배율(outgoingDamageMul) -> attackDamage Stat percent modifier로 반영
    if (!Mathf.Approximately(f.outgoingDamageMul, lastOutgoingDamageMul))
    {
      float newPercent = f.outgoingDamageMul - 1f;
      float oldPercent = lastOutgoingDamageMul - 1f;
      float delta = newPercent - oldPercent;

      attackDamage.AddPercentModifier(delta);
      lastOutgoingDamageMul = f.outgoingDamageMul;
    }

    // ⚠ moveBlocked/attackBlocked는 여기서 Stat로 “강제 0” 처리하지 않음.
    // 이유: 기존 이동/공격 로직을 깨지 않기 위해.
    // 대신 CanMove/CanAttack를 추가했으니, 이동/공격 쪽에서 참조하면 CC가 완성됨.
  }

  public void SetCharacterType(CharacterType type)
  {
    characterType = type;
  }

  /// <summary>
  /// 플레이어의 "최종 공격력 배율"을 반환합니다.
  /// 예: 기본 공격력이 10, 현재 최종 공격력이 15이면 1.5를 반환
  /// </summary>
  public float WeaponDamageMultiplier
  {
    get
    {
      float baseValue = Mathf.Max(0.0001f, attackDamage.BaseValue);
      return attackDamage.GetValue() / baseValue;
    }
  }

  /// <summary>
  /// 플레이어의 "최종 공격속도 배율"을 반환합니다.
  /// 예: 기본 공격속도가 1.0, 현재 최종 공격속도가 1.25이면 1.25를 반환
  /// </summary>
  public float WeaponAttackSpeedMultiplier
  {
    get
    {
      float baseValue = Mathf.Max(0.0001f, attackSpeed.BaseValue);
      return attackSpeed.GetValue() / baseValue;
    }
  }

  /// <summary>
  /// 무기의 기본 데미지에 플레이어의 최종 공격력 배율을 적용합니다.
  /// </summary>
  public float ApplyWeaponDamageMultiplier(float baseWeaponDamage)
  {
    return baseWeaponDamage * WeaponDamageMultiplier;
  }

  /// <summary>
  /// 무기의 기본 공격 주기(fireRate)에 플레이어의 최종 공격속도 배율을 적용합니다.
  /// 공격속도가 높아질수록 실제 공격 주기는 더 짧아집니다.
  /// </summary>
  public float ApplyWeaponFireRate(float baseWeaponFireRate)
  {
    return baseWeaponFireRate / Mathf.Max(0.0001f, WeaponAttackSpeedMultiplier);
  }

  public void ApplyStatChange(StatType type, float flat, float percent)
  {
    switch (type)
    {
      case StatType.AttackDamage:
        attackDamage.AddPercentModifier(percent);
        break;
      case StatType.AttackRange:
        attackRange.AddFixedModifier(flat);
        attackRange.AddPercentModifier(percent);
        break;
      case StatType.AttackSpeed:
        attackSpeed.AddFixedModifier(flat);
        attackSpeed.AddPercentModifier(percent);
        break;
      case StatType.MaxHP:
        maxHP.AddPercentModifier(percent);
        break;
      case StatType.MoveSpeed:
        moveSpeed.AddFixedModifier(flat);
        moveSpeed.AddPercentModifier(percent);
        break;
    }
  }

  // 게임 시작 시 호출됩니다.
  private void Start()
  {
    InitCharacter(characterType);
    GameManager.Instance.NotifyPlayerSpawned(); // GameManager에 플레이어 생성 알림
  }

  private void OnDestroy()
  {
    if (Instance == this)
      Instance = null;
  }

  /// <summary>
  /// 캐릭터 타입에 따라 스탯을 초기화합니다.
  /// </summary>
  public void InitCharacter(CharacterType type)
  {
    RemoveAppliedTraitCombatBonuses();

    // CSV 값이 있으면 덮어쓰기
    if (CharacterBalanceLoader.DB != null)
    {
      string id = type.ToString().ToLower();   // ★ "Hacker" -> "hacker"
      if (CharacterBalanceLoader.DB.rows.TryGetValue(id, out var row))
      {
        if (row.baseHealth > 0f) maxHP.BaseValue = row.baseHealth;
        if (row.baseAttackDamage > 0f) attackDamage.BaseValue = row.baseAttackDamage;
        if (row.baseAttackRange > 0f) attackRange.BaseValue = row.baseAttackRange;
        if (row.baseAttackSpeed > 0f) attackSpeed.BaseValue = row.baseAttackSpeed;
        if (row.baseMoveSpeed > 0f) moveSpeed.BaseValue = row.baseMoveSpeed;

        Debug.Log($"[Player] CSV 적용 성공: {id} | HP={maxHP.BaseValue}, ATK={attackDamage.BaseValue}, RANGE={attackRange.BaseValue}, ASPD={attackSpeed.BaseValue}, MOVE={moveSpeed.BaseValue}");
      }
      else
      {
        Debug.LogWarning($"[Player] CSV에서 '{id}' 키를 찾지 못했습니다.");
      }
    }
    else
    {
      Debug.LogWarning("[Player] CharacterBalanceLoader.DB가 null입니다.");
    }

    // HP는 maxHP 기준으로 즉시 동기화 (스폰 직후 currentHP=0 문제 방지)
    EnsureHpInitialized(refillToMax: true);

    Debug.Log($"[Player] {type} 캐릭터 초기화 완료: HP={currentHP.BaseValue}, ATK={attackDamage.BaseValue}");
  }

  public override void TakeDamage(float amount, WeaponBase sourceWeapon)
  {
    if (HasTrait("nano_armor"))
    {
      amount *= GetNanoArmorDamageMultiplier();
    }

    EnergyShieldBarrier barrier = GetComponent<EnergyShieldBarrier>();
    if (amount > 0f && barrier != null && barrier.TryConsume())
      amount = 0f;

    float hpBeforeHit = currentHP != null ? currentHP.CurrentValue : 0f;
    base.TakeDamage(amount, sourceWeapon);
    float hpLost = Mathf.Max(0f, hpBeforeHit - currentHP.CurrentValue);

    if (hpLost > 0f && UIManager.Instance != null)
      UIManager.Instance.ShowDamageText(transform.position, hpLost);

    if (hpLost > 0f && HasTrait("reactive_exoskeleton"))
    {
      TriggerReactiveExoskeleton(hpLost);
    }
  }

  public int GetTraitLevel(string traitId)
  {
    // 로비 특성 데이터와 UI는 유지하되 인게임 플레이어에게는 적용하지 않습니다.
    return 0;
  }

  public bool HasTrait(string traitId)
  {
    return GetTraitLevel(traitId) > 0;
  }

  public float GetCriticalBreakthroughMultiplier()
  {
    if (!HasTrait("critical_breakthrough"))
      return 1f;

    float maxValue = Mathf.Max(1f, maxHP.GetValue());
    float missingRatio = 1f - Mathf.Clamp01(currentHP.CurrentValue / maxValue);
    return 1f + missingRatio;
  }

  public float GetVirusDevelopmentMultiplier()
  {
    int level = GetTraitLevel("virus_development");
    return level <= 0 ? 1f : 1f + 0.35f * level;
  }

  public float GetNanoArmorDamageMultiplier()
  {
    int level = GetTraitLevel("nano_armor");
    return level <= 0 ? 1f : Mathf.Clamp01(1f - 0.05f * level);
  }

  public float GetKnockbackResistanceMultiplier()
  {
    int level = GetTraitLevel("inertia_frame");
    return level <= 0 ? 1f : Mathf.Clamp01(1f - 0.10f * level);
  }

  public float GetComputeOptimizationCooldownMultiplier()
  {
    int level = GetTraitLevel("compute_optimization");
    return level <= 0 ? 1f : Mathf.Max(0.1f, 1f - 0.05f * level);
  }

  public float GetFacilityAugmentationDurationMultiplier()
  {
    int level = GetTraitLevel("facility_augmentation");
    return level <= 0 ? 1f : 1f + 0.10f * level;
  }

  public float GetOverchargedBatteryTickMultiplier()
  {
    int level = GetTraitLevel("overcharged_battery");
    return level <= 0 ? 1f : Mathf.Max(0.1f, 1f - 0.10f * level);
  }

  public float GetCompileNodeExpansionMultiplier()
  {
    int level = GetTraitLevel("compile_node_expansion");
    return level <= 0 ? 1f : 1f + 0.10f * level;
  }

  public float GetInertiaChargeMultiplier()
  {
    int level = GetTraitLevel("inertia_charge");
    if (level <= 0)
      return 1f;

    float baseValue = Mathf.Max(0.0001f, moveSpeed.BaseValue);
    return Mathf.Max(1f, moveSpeed.GetValue() / baseValue);
  }

  public float GetSuperconductiveCircuitsDurationMultiplier()
  {
    int level = GetTraitLevel("superconductive_circuits");
    return level <= 0 ? 1f : 1f + 0.10f * level;
  }

  public int GetBandwidthExpansionBonusCount()
  {
    return HasTrait("bandwidth_expansion") ? 2 : 0;
  }

  public float GetBandwidthExpansionCloneMultiplier()
  {
    return HasTrait("bandwidth_expansion") ? 0.7f : 1f;
  }

  private void TriggerReactiveExoskeleton(float incomingDamage)
  {
    int level = GetTraitLevel("reactive_exoskeleton");
    if (level <= 0)
      return;

    float radius = 1.5f + 0.25f * level;
    float damage = Mathf.Max(1f, incomingDamage * 0.10f * level);

    Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, radius);
    foreach (Collider2D hit in hits)
    {
      if (hit == null || !hit.CompareTag("Enemy"))
        continue;

      Character enemy = hit.GetComponentInParent<Character>();
      if (enemy == null || enemy == this || enemy.IsDead)
        continue;

      enemy.TakeDamage(damage, null);
    }
  }

  // 부모 클래스(Character)의 Die 메서드를 오버라이드(재정의)하여
  // 플레이어에게 특화된 죽음 처리 로직을 구현합니다.
  protected override void Die()
  {
    if (IsDead) return;
    base.Die();
    GetComponent<SpriteHitFlash>()?.Clear();

    Debug.Log($"{gameObject.name} (플레이어)가 죽었습니다!");
    GameAnalyticsTracker.TrackPlayerDeath(this);

    if (SoundManager.Instance != null)
    {
      SoundManager.Instance.PlayPlayerDeath();
      SoundManager.Instance.PlayGameOver();
    }

    // GameManager에 플레이어의 죽음을 알리고 골드를 저장합니다.
    if (GameManager.Instance != null)
    {
      GameManager.Instance.OnPlayerDeath();
    }

    OnPlayerDied?.Invoke();

    if (characterType != CharacterType.Hacker || !TryPlayDeathAnimation(out float deathLength))
    {
      Destroy(gameObject);
      return;
    }

    PlayerController controller = GetComponent<PlayerController>();
    if (controller != null)
      controller.enabled = false;

    Rigidbody2D body = GetComponent<Rigidbody2D>();
    if (body != null)
    {
      body.velocity = Vector2.zero;
      body.simulated = false;
    }

    Collider2D[] colliders = GetComponents<Collider2D>();
    for (int i = 0; i < colliders.Length; i++)
    {
      if (colliders[i] != null)
        colliders[i].enabled = false;
    }

    StartCoroutine(DestroyAfterDeathAnimation(deathLength));
  }

  private bool TryPlayDeathAnimation(out float clipLength)
  {
    clipLength = 0f;
    Animator animator = GetComponent<Animator>();
    if (animator == null || animator.runtimeAnimatorController == null)
      return false;

    bool hasDieTrigger = false;
    foreach (AnimatorControllerParameter parameter in animator.parameters)
    {
      if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == "Die")
      {
        hasDieTrigger = true;
        break;
      }
    }

    if (!hasDieTrigger)
      return false;

    animator.updateMode = AnimatorUpdateMode.UnscaledTime;
    animator.SetTrigger("Die");

    AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
    for (int i = 0; i < clips.Length; i++)
    {
      AnimationClip clip = clips[i];
      if (clip != null && clip.name == "Hacker_Die")
      {
        clipLength = clip.length;
        return true;
      }
    }

    clipLength = 2.0833333f;
    return true;
  }

  private IEnumerator DestroyAfterDeathAnimation(float seconds)
  {
    yield return new WaitForSecondsRealtime(Mathf.Max(0f, seconds));
    Destroy(gameObject);
  }

  // 플레이어가 경험치를 얻었을 때 호출되는 메서드입니다.
  public void GainExperience(int amount) //경험치CSV 기반 경험치 획득 처리
  {
    if (IsMaxLevel)
    {
      experience = 0;
      OnExpChanged?.Invoke(experience, RequiredExpForNextLevel);
      return;
    }

    experience += amount;

    OnExpChanged?.Invoke(experience, RequiredExpForNextLevel);

    CheckLevelUp();
  }

  // 매 프레임마다 인스펙터 표시용 값 업데이트 및 입력 처리
  private void Update()
  {
    if (IsDead) return;

    SyncBuffMultipliersToStats(); // (추가) 

    // R키로 신경링크 발동 (로컬 플레이어만)
    if (Input.GetKeyDown(KeyCode.R))
    {
      ExecuteNeuralLink();
    }
  }

  // ===================== 레벨업 로직 =====================

  private void CheckLevelUp() //경험치CSV 기반 레벨업 체크
  {
    while (!IsMaxLevel && experience >= RequiredExpForNextLevel)
    {
      experience -= RequiredExpForNextLevel;
      LevelUpInternal();
    }

    if (IsMaxLevel)
    {
      experience = 0;
    }

    OnExpChanged?.Invoke(experience, RequiredExpForNextLevel);
  }

  private void LevelUpInternal() // 경험치CSV 기반 레벨업 처리
  {
    if (IsMaxLevel) return;

    level++;

    Debug.Log($"🎉 레벨업! 현재 레벨: {level} / 최대 레벨: {MaxLevel} | 다음 필요 경험치: {RequiredExpForNextLevel}");

    OnLevelUp?.Invoke(level);
  }

  public void PlayLevelUpVfx()
  {
    if (levelUpVfxPrefab == null) return;

    if (activeLevelUpVfx != null)
      Destroy(activeLevelUpVfx);

    SpriteRenderer playerRenderer = GetComponentInChildren<SpriteRenderer>();
    Vector3 footPosition = playerRenderer != null
      ? new Vector3(playerRenderer.bounds.center.x, playerRenderer.bounds.min.y, transform.position.z)
      : transform.position;

    activeLevelUpVfx = Instantiate(levelUpVfxPrefab, transform);
    activeLevelUpVfx.transform.position = footPosition + (Vector3)levelUpVfxOffset;
    activeLevelUpVfx.transform.localRotation = Quaternion.identity;
    activeLevelUpVfx.transform.localScale = Vector3.one * levelUpVfxScale;

    Animator animator = activeLevelUpVfx.GetComponentInChildren<Animator>();
    if (animator != null)
      animator.updateMode = AnimatorUpdateMode.UnscaledTime;

    StartCoroutine(DestroyLevelUpVfxAfterDelay(activeLevelUpVfx));
  }

  private IEnumerator DestroyLevelUpVfxAfterDelay(GameObject instance)
  {
    yield return new WaitForSecondsRealtime(levelUpVfxLifetime);
    if (instance != null)
      Destroy(instance);
    if (activeLevelUpVfx == instance)
      activeLevelUpVfx = null;
  }

  #region Cyber Psycho
  /// <summary>
  /// 로비 특성창에서 누적된 사이코 잠식도를 인게임 시작 시 적용합니다.
  /// </summary>
  private void ApplyLobbyTraitPsychoCorruption(CharacterType type)
  {
    if (TraitManager.Instance == null)
    {
      Debug.LogWarning("[Player] TraitManager를 찾지 못해 로비 사이코 잠식도를 적용하지 못했습니다.");
      return;
    }

    RemoveAllPsychoCorruptionEffects();
    has30PercentEffect = false;
    has60PercentEffect = false;
    has100PercentEffect = false;
    IsBerserk = false;
    CancelBerserkWarning();

    TraitCategory category = type == CharacterType.Cyborg
      ? TraitCategory.Cyborg
      : TraitCategory.Hacker;

    psychoCorruption = Mathf.Clamp(
      TraitManager.Instance.GetCurrentPsychoCorruption(category),
      0f,
      100f);

    OnPsychoCorruptionChanged?.Invoke(psychoCorruption, 100f);
    UpdatePsychoCorruptionEffects();

    Debug.Log($"[Player] 로비 특성 사이코 잠식도 적용: {type} | {psychoCorruption:F1}%");
  }

  /// <summary>
  /// 사이버사이코 잠식도를 감소시킵니다.
  /// 잠식도 감소 아이템이 이 함수를 호출합니다.
  /// </summary>
  public void ReduceCyberPsycho(float amount)
  {
    psychoCorruption = Mathf.Clamp(psychoCorruption - amount, 0f, 100f);
    OnPsychoCorruptionChanged?.Invoke(psychoCorruption, 100f);

    UpdatePsychoCorruptionEffects();

    Debug.Log($"[Player] 사이코 잠식도 감소: -{amount} | 현재 잠식도: {psychoCorruption:F1}%");
  }

  /// <summary>
  /// 사이코 잠식도를 추가합니다.
  /// </summary>
  /// <param name="amount">증가할 양 (퍼센트)</param>
  public void AddPsychoCorruption(float amount)
  {
    float previousPsychoCorruption = psychoCorruption;
    psychoCorruption = Mathf.Clamp(psychoCorruption + amount, 0f, 100f);
    OnPsychoCorruptionChanged?.Invoke(psychoCorruption, 100f);
    TrackPsychoThresholds(previousPsychoCorruption, psychoCorruption, amount);

    UpdatePsychoCorruptionEffects();

    Debug.Log($"사이코 잠식도: {psychoCorruption:F1}%");
  }

  private void TrackPsychoThresholds(float previousValue, float currentValue, float addedAmount)
  {
    TrackPsychoThreshold(previousValue, currentValue, addedAmount, 30f);
    TrackPsychoThreshold(previousValue, currentValue, addedAmount, 60f);
    TrackPsychoThreshold(previousValue, currentValue, addedAmount, 100f);
  }

  private void TrackPsychoThreshold(float previousValue, float currentValue, float addedAmount, float threshold)
  {
    if (previousValue < threshold && currentValue >= threshold)
    {
      GameAnalyticsTracker.TrackPsychoThresholdReached(characterType, threshold, currentValue, addedAmount);
    }
  }

  /// <summary>
  /// 사이코 잠식도 효과를 업데이트합니다.
  /// </summary>
  private void UpdatePsychoCorruptionEffects()
  {
    // 30% 효과 적용/제거
    if (psychoCorruption >= 30f && !has30PercentEffect)
    {
      Apply30PercentEffect();
      has30PercentEffect = true;
    }
    else if (psychoCorruption < 30f && has30PercentEffect)
    {
      Remove30PercentEffect();
      has30PercentEffect = false;
    }

    // 60% 효과 적용/제거
    if (psychoCorruption >= 60f && !has60PercentEffect)
    {
      Apply60PercentEffect();
      has60PercentEffect = true;
    }
    else if (psychoCorruption < 60f && has60PercentEffect)
    {
      Remove60PercentEffect();
      has60PercentEffect = false;
    }

    // 100% 도달 시 3초간 시각 경고 후 통제 불가 폭주 상태로 전환합니다.
    if (psychoCorruption >= 100f && !has100PercentEffect && berserkWarningRoutine == null)
    {
      berserkWarningRoutine = StartCoroutine(BerserkWarningCoroutine());
    }
    else if (psychoCorruption < 100f && berserkWarningRoutine != null)
    {
      CancelBerserkWarning();
    }
  }

  private IEnumerator BerserkWarningCoroutine()
  {
    float elapsed = 0f;
    while (elapsed < BerserkWarningDuration)
    {
      if (psychoCorruption < 100f)
      {
        berserkWarningRoutine = null;
        PsychoCorruptionScreenEffect.SetWarningProgress(0f);
        yield break;
      }

      elapsed += Time.unscaledDeltaTime;
      PsychoCorruptionScreenEffect.SetWarningProgress(Mathf.Clamp01(elapsed / BerserkWarningDuration));
      yield return null;
    }

    berserkWarningRoutine = null;
    PsychoCorruptionScreenEffect.SetWarningProgress(0f);
    has100PercentEffect = true;
    StartBerserkState();
  }

  private void CancelBerserkWarning()
  {
    if (berserkWarningRoutine != null)
      StopCoroutine(berserkWarningRoutine);
    berserkWarningRoutine = null;
    PsychoCorruptionScreenEffect.SetWarningProgress(0f);
  }

  /// <summary>
  /// 30% 효과: 이동속도 +25%, 공격속도 +25%
  /// </summary>
  private void Apply30PercentEffect()
  {
    moveSpeed.AddPercentModifier(0.25f);
    attackSpeed.AddPercentModifier(0.25f);
    originalMoveSpeedPercent += 0.25f;
    originalAttackSpeedPercent += 0.25f;

    float newMoveSpeed = moveSpeed.GetValue();
    float newAttackSpeed = attackSpeed.GetValue();
    Debug.Log($"사이코 잠식도 30% 달성: 이동속도/공격속도 +25% | 이동속도: {newMoveSpeed:F2} | 공격속도: {newAttackSpeed:F2}");
  }

  private void Remove30PercentEffect()
  {
    moveSpeed.AddPercentModifier(-0.25f);
    attackSpeed.AddPercentModifier(-0.25f);
    originalMoveSpeedPercent -= 0.25f;
    originalAttackSpeedPercent -= 0.25f;
  }

  /// <summary>
  /// 60% 효과: 대미지 +25%
  /// </summary>
  private void Apply60PercentEffect()
  {
    attackDamage.AddPercentModifier(0.25f);
    originalDamagePercent += 0.25f;

    float newDamage = attackDamage.GetValue();
    Debug.Log($"사이코 잠식도 60% 달성: 대미지 +25% | 공격력: {newDamage:F2}");
  }

  private void Remove60PercentEffect()
  {
    attackDamage.AddPercentModifier(-0.25f);
    originalDamagePercent -= 0.25f;
  }

  /// <summary>
  /// 100% 효과: 폭주 상태 시작
  /// </summary>
  private void StartBerserkState()
  {
    if (IsBerserk) return; // 이미 폭주 상태면 중복 실행 방지

    IsBerserk = true;
    OnBerserkStarted?.Invoke();

    // 현재 체력의 30% 감소
    float healthLoss = currentHP.CurrentValue * 0.3f;
    currentHP.CurrentValue = Mathf.Max(1f, currentHP.CurrentValue - healthLoss);

    // 이동속도/공격속도/대미지 +50% (기존 효과와 중첩)
    moveSpeed.AddPercentModifier(0.50f);
    attackSpeed.AddPercentModifier(0.50f);
    attackDamage.AddPercentModifier(0.50f);
    originalMoveSpeedPercent += 0.50f;
    originalAttackSpeedPercent += 0.50f;
    originalDamagePercent += 0.50f;

    Debug.Log($"⚠️ 폭주 상태 시작! {berserkDuration:F1}초간 통제 불가, 스탯 +50%");

    // 설정된 지속시간 후 폭주 상태 종료
    StartCoroutine(BerserkStateCoroutine());
  }

  /// <summary>
  /// 폭주 상태 코루틴
  /// </summary>
  private IEnumerator BerserkStateCoroutine()
  {
    yield return new WaitForSeconds(berserkDuration);

    EndBerserkState();
  }

  /// <summary>
  /// 폭주 상태 종료
  /// </summary>
  private void EndBerserkState()
  {
    if (!IsBerserk) return;

    IsBerserk = false;
    OnBerserkEnded?.Invoke();

    // 모든 사이코 잠식도 효과 제거
    RemoveAllPsychoCorruptionEffects();

    // 사이코 잠식도 0%로 리셋
    psychoCorruption = 0f;
    OnPsychoCorruptionChanged?.Invoke(psychoCorruption, 100f);

    // 효과 플래그 리셋
    has30PercentEffect = false;
    has60PercentEffect = false;
    has100PercentEffect = false;
    CancelBerserkWarning();

    Debug.Log("폭주 상태 종료. 사이코 잠식도 0%로 리셋");
  }

  /// <summary>
  /// 모든 사이코 잠식도 효과를 제거합니다.
  /// </summary>
  private void RemoveAllPsychoCorruptionEffects()
  {
    // 모든 퍼센트 수정자 제거
    if (originalMoveSpeedPercent > 0f)
    {
      moveSpeed.AddPercentModifier(-originalMoveSpeedPercent);
      originalMoveSpeedPercent = 0f;
    }

    if (originalAttackSpeedPercent > 0f)
    {
      attackSpeed.AddPercentModifier(-originalAttackSpeedPercent);
      originalAttackSpeedPercent = 0f;
    }

    if (originalDamagePercent > 0f)
    {
      attackDamage.AddPercentModifier(-originalDamagePercent);
      originalDamagePercent = 0f;
    }
  }

  private void ApplyTraitCombatBonuses()
  {
    if (TraitManager.Instance == null)
    {
      Debug.LogWarning("[Player] TraitManager를 찾지 못해 시작 특성 보너스를 적용하지 못했습니다.");
      return;
    }

    ApplyTraitPercentBonus("hydraulic_motor_amp", StatType.AttackDamage, 5f, ref appliedTraitDamagePercent);
    ApplyTraitPercentBonus("energy_overload", StatType.AttackDamage, 5f, ref appliedTraitDamagePercent);

    ApplyTraitPercentBonus("plasma_strand", StatType.AttackSpeed, 5f, ref appliedTraitAttackSpeedPercent);

    ApplyTraitPercentBonus("radar", StatType.AttackRange, 10f, ref appliedTraitAttackRangePercent);
    ApplyTraitPercentBonus("output_optimization", StatType.AttackRange, 5f, ref appliedTraitAttackRangePercent);

    ApplyTraitPercentBonus("exoskeleton", StatType.MoveSpeed, 10f, ref appliedTraitMoveSpeedPercent);

    Debug.Log($"[Player] 시작 특성 보너스 적용 완료: DMG +{appliedTraitDamagePercent * 100f:F0}%, ASPD +{appliedTraitAttackSpeedPercent * 100f:F0}%, RANGE +{appliedTraitAttackRangePercent * 100f:F0}%, MOVE +{appliedTraitMoveSpeedPercent * 100f:F0}%");
  }

  private void RemoveAppliedTraitCombatBonuses()
  {
    if (appliedTraitMoveSpeedPercent > 0f)
    {
      moveSpeed.AddPercentModifier(-appliedTraitMoveSpeedPercent);
      appliedTraitMoveSpeedPercent = 0f;
    }

    if (appliedTraitAttackSpeedPercent > 0f)
    {
      attackSpeed.AddPercentModifier(-appliedTraitAttackSpeedPercent);
      appliedTraitAttackSpeedPercent = 0f;
    }

    if (appliedTraitDamagePercent > 0f)
    {
      attackDamage.AddPercentModifier(-appliedTraitDamagePercent);
      appliedTraitDamagePercent = 0f;
    }

    if (appliedTraitAttackRangePercent > 0f)
    {
      attackRange.AddPercentModifier(-appliedTraitAttackRangePercent);
      appliedTraitAttackRangePercent = 0f;
    }
  }

  private void ApplyTraitPercentBonus(string traitId, StatType statType, float percentPerLevel, ref float appliedPercentCache)
  {
    if (TraitManager.Instance == null)
      return;

    int level = TraitManager.Instance.GetTraitLevel(traitId);
    if (level <= 0)
      return;

    float bonusPercent = percentPerLevel * level / 100f;
    if (bonusPercent <= 0f)
      return;

    switch (statType)
    {
      case StatType.AttackDamage:
        attackDamage.AddPercentModifier(bonusPercent);
        break;
      case StatType.AttackRange:
        attackRange.AddPercentModifier(bonusPercent);
        break;
      case StatType.AttackSpeed:
        attackSpeed.AddPercentModifier(bonusPercent);
        break;
      case StatType.MoveSpeed:
        moveSpeed.AddPercentModifier(bonusPercent);
        break;
      default:
        return;
    }

    appliedPercentCache += bonusPercent;
  }

  #endregion

  #region Neural Link
  // ===================== 신경 링크 시스템 =====================

  /// <summary>
  /// 신경링크 게이지를 추가합니다.
  /// </summary>
  /// <param name="amount">증가할 양 (퍼센트)</param>
  public void AddNeuralLinkGauge(float amount)
  {
    neuralLinkGauge = Mathf.Clamp(neuralLinkGauge + amount, 0f, 100f);
    OnNeuralLinkGaugeChanged?.Invoke(neuralLinkGauge, 100f);

    Debug.Log($"신경링크 게이지: {neuralLinkGauge:F1}%");
  }

  /// <summary>
  /// 실제 신경링크 로직을 실행 (로컬/원격 공용)
  /// </summary>
  public void ExecuteNeuralLink()
  {
    if (neuralLinkGauge < 100f)
    {
      Debug.Log($"신경링크 게이지 부족: {neuralLinkGauge:F1}% / 100%");
      return;
    }

    float gaugeBeforeUse = neuralLinkGauge;

    // 게이지 소모
    neuralLinkGauge = 0f;
    OnNeuralLinkGaugeChanged?.Invoke(neuralLinkGauge, 100f);

    // 캐릭터 타입에 따라 다른 효과 발동
    if (characterType == CharacterType.Hacker)
    {
      ActivateHackerNeuralLink();
    }
    else if (characterType == CharacterType.Cyborg)
    {
      ActivateCyborgNeuralLink();
    }

    OnNeuralLinkActivated?.Invoke(characterType);
    GameAnalyticsTracker.TrackNeuralLinkUsed(characterType, gaugeBeforeUse, 5f);
    Debug.Log($"신경링크 발동! ({characterType})");
  }

  /// <summary>
  /// 해커 플레이 시: 사이보그 난입 + 지면 강타 + 화면 내 적 스턴 5초
  /// </summary>
  private void ActivateHackerNeuralLink()
  {
    // 화면 전체 범위 계산
    Camera cam = Camera.main;
    if (cam == null) return;

    float worldHeight = cam.orthographicSize * 2f;
    float worldWidth = worldHeight * cam.aspect;
    Vector3 screenCenter = cam.transform.position;

    // 사이보그 난입 위치 (플레이어 근처)
    Vector3 cyborgSpawnPos = transform.position + Vector3.up * 2f;

    // 지면 강타 이펙트 (플레이어 위치)
    CreateGroundSlamEffect(transform.position);

    // 화면 내 모든 적 스턴 5초
    StunAllEnemiesInScreen(screenCenter, worldWidth, worldHeight, 5f);

    Debug.Log("해커 신경링크: 사이보그 난입 + 지면 강타 + 적 스턴 5초");
  }

  /// <summary>
  /// 사이보그 플레이 시: 해커 데이터 스톰 + 화면 내 적 마비 5초
  /// </summary>
  private void ActivateCyborgNeuralLink()
  {
    // 화면 전체 범위 계산
    Camera cam = Camera.main;
    if (cam == null) return;

    float worldHeight = cam.orthographicSize * 2f;
    float worldWidth = worldHeight * cam.aspect;
    Vector3 screenCenter = cam.transform.position;

    // 데이터 스톰 이펙트 (화면 전체)
    CreateDataStormEffect(screenCenter, worldWidth, worldHeight);

    // 화면 내 모든 적 마비 5초
    ParalyzeAllEnemiesInScreen(screenCenter, worldWidth, worldHeight, 5f);

    Debug.Log("사이보그 신경링크: 해커 데이터 스톰 + 적 마비 5초");
  }

  /// <summary>
  /// 화면 내 모든 적을 스턴시킵니다.
  /// </summary>
  private void StunAllEnemiesInScreen(Vector3 center, float width, float height, float duration)
  {
    // 화면 범위 내의 모든 적 찾기
    Collider2D[] enemies = Physics2D.OverlapBoxAll(center, new Vector2(width, height), 0f);

    foreach (var col in enemies)
    {
      if (col.CompareTag("Enemy"))
      {
        EnemyController enemyController = col.GetComponent<EnemyController>();
        if (enemyController != null)
        {
          BuffUtil.Apply(enemyController.gameObject, new SlowDebuff(0f, duration)); //변경: StunDebuff -> SlowDebuff(0f)로 대체
        }
      }
    }
  }

  /// <summary>
  /// 화면 내 모든 적을 마비시킵니다.
  /// </summary>
  private void ParalyzeAllEnemiesInScreen(Vector3 center, float width, float height, float duration)
  {
    // 화면 범위 내의 모든 적 찾기
    Collider2D[] enemies = Physics2D.OverlapBoxAll(center, new Vector2(width, height), 0f);

    foreach (var col in enemies)
    {
      if (col.CompareTag("Enemy"))
      {
        EnemyController enemyController = col.GetComponent<EnemyController>();
        if (enemyController != null)
        {
          BuffUtil.Apply(enemyController.gameObject, new SlowDebuff(0f, duration));
        }
      }
    }
  }

  /// <summary>
  /// 지면 강타 이펙트 생성
  /// </summary>
  private void CreateGroundSlamEffect(Vector3 position)
  {
    // 시각적 이펙트 (원형 충격파)
    NeoSurvive.UI.VisualEffectHelper.CreateCircleEffect(position, 3f, Color.yellow, 0.5f);
  }

  /// <summary>
  /// 데이터 스톰 이펙트 생성
  /// </summary>
  private void CreateDataStormEffect(Vector3 center, float width, float height)
  {
    // 화면 전체에 데이터 스톰 이펙트 (여러 개의 원형 이펙트)
    int effectCount = 5;
    for (int i = 0; i < effectCount; i++)
    {
      Vector3 randomPos = center + new Vector3(
          Random.Range(-width * 0.4f, width * 0.4f),
          Random.Range(-height * 0.4f, height * 0.4f),
          0f
      );
      NeoSurvive.UI.VisualEffectHelper.CreateCircleEffect(randomPos, 2f, Color.cyan, 1f);
    }
  }

  #endregion

#if UNITY_EDITOR
  // 에디터에서 공격 범위를 시각적으로 보여주는 기즈모입니다.
  private void OnDrawGizmosSelected()
  {
    Gizmos.color = Color.blue;
    if (attackRange != null)
      Gizmos.DrawWireSphere(transform.position, attackRange.GetValue());
  }
#endif
}
