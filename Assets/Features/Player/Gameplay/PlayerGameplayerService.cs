using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerGameplayService : MonoBehaviour, IStatHandler, IDamageable
{
    [SerializeField] private CharacterBattleState characterData;
    [SerializeField] private Rigidbody2D rb;
    [SerializeField] private IInputService inputService;
    private PlayerMovement playerMovement;
    private PlayerDash playerDash;
    private PlayerCombat playerCombat;
    [SerializeField] private bool inputEnabled = false;
    public bool isControlled = false;

    /// <summary>When true, enemies ignore this ship (set by the Stealth skill).</summary>
    public bool IsStealthed { get; set; }

    // Cached DI references
    private IGameplayManager gameplayManager;
    private IFollowerManager followerManager;

    public bool isDead => characterData.isDead;

    public void Initialize()
    {
        // Cache DI references
        gameplayManager = ServiceLocator.Get<IGameplayManager>();
        followerManager = ServiceLocator.Get<IFollowerManager>();

        // For now Its we'll pass the characterGameState rather than passing just the needed value.
        // Just for convinience
        rb = GetComponent<Rigidbody2D>();
        var baseConfig = characterData.data.GetInstance();
        playerMovement = GetComponent<PlayerMovement>();
        playerMovement.Initialize(rb, baseConfig.moveSpeed);

        playerDash = GetComponent<PlayerDash>();
        playerDash.Initialize(characterData, rb);

        playerCombat = GetComponent<PlayerCombat>();
        // Ships are fully automatic: no player input reaches combat. ShipAI moves and fires,
        // SkillAutoCaster casts skills.
        playerCombat.Initialize(null, characterData);

        characterData.onDeath += HandleDeath;

        Debug.Log("[PlayerGameplayService] Succesfully initialized");
    }
    public void SetInputEnabled(bool enabled)
    {
        // This differenciates the controlled player and the manager
        inputEnabled = enabled;
        isControlled = enabled;
    }
    void Update()
    {
        if (gameplayManager == null || !gameplayManager.IsGameActive || isDead) return;

        // Immunity timer and queued commands. Movement and firing come from ShipAI.
        playerCombat.TickUpdate();
    }

    // Setting Dependencies
    public void SetCharacterData(CharacterBattleState data)
    {
        characterData = data;
    }
    public void SetInputService(IInputService data)
    {
        // We can now change input Service based on scene
        inputService = data;
    }
    public void TakeDamage(float val, GameObject source = null) => playerCombat.TakeDamage(val, source);
    public void HandleDeath()
    {
        Debug.Log("Handling Character Death!");

        gameObject.GetComponent<CircleCollider2D>().enabled = false;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.bodyType = RigidbodyType2D.Static;
        }

        gameObject.GetComponent<SpriteRenderer>().color = Color.gray;
        gameObject.layer = LayerMask.NameToLayer("Dead");

        // Destroyed ships stay down for the rest of the run.
        if (TryGetComponent<ShipAI>(out var ai)) ai.Halt();

        int alive = 0;
        var ships = followerManager?.GetShips();
        if (ships != null)
            foreach (var s in ships)
                if (s != null && !s.isDead) alive++;

        SceneEventBus.Publish(new ShipDestroyedEvent
        {
            CharacterId = GetCharacterID(),
            AliveShips = alive,
        });
    }
    public bool IsDead() => isDead;
    public string GetCharacterID() => characterData.data.GetID();
    public CharacterBattleState GetCharacterState() => characterData;

    public void AddStatProvider(IStatProvider provider) =>
        characterData.AddStatProvider(provider);

    public void RemoveStatProvider(IStatProvider provider) =>
        characterData.RemoveStatProvider(provider);
    public float GetStat(string statId) => characterData.GetStat(statId);
    public void Fire()
    {
        playerCombat.HandleTrigger();
    }
    // Temporary Change on weapon effects
    public void UpdateFireRate(float rate)
    {
        playerCombat.UpdateFireRate(rate);
    }
    public float GetFirerate() => playerCombat.GetFirerate();
}
