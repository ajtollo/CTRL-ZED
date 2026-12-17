using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.TextCore.Text;

public class FollowerManager : MonoBehaviour, IFollowerManager
{
    public Unity.Cinemachine.CinemachineVirtualCamera focusCamera;
    public GameplayUIController gameplayUI;
    private Transform globalTargetPlayer;
    [SerializeField] private FollowerSpawn followerSpawn;

    [SerializeField] private FollowerService service = new();
    public event Action OnSwitch;
    private List<PlayerGameplayService> ships = new();
    public List<GameObject> Initialize(List<CharacterBattleState> data)
    {
        List<Follower> followers = followerSpawn.SpawnedFollowers(data);
        List<GameObject> followerObjects = followers.Select(f => f.gameObject).ToList();

        service.Initialize(followers);
        ships = followers.Select(f => f.GetComponent<PlayerGameplayService>()).ToList();

        // Auto-battle: ShipAI replaces Follower movement and player input; SkillAutoCaster casts skills.
        var core = ServiceLocator.TryGet<OSCore>();
        Transform coreTransform = core != null ? core.transform : null;
        for (int i = 0; i < followers.Count; i++)
        {
            var go = followers[i].gameObject;
            followers[i].enabled = false;

            if (!go.TryGetComponent<ShipAI>(out var ai)) ai = go.AddComponent<ShipAI>();
            ai.Initialize(ships[i], coreTransform, i, followers.Count);

            if (!go.TryGetComponent<SkillAutoCaster>(out var caster)) caster = go.AddComponent<SkillAutoCaster>();
            caster.Initialize(ships[i], go.GetComponentInChildren<SkillHolder>());
        }

        // Camera frames the arena around the core instead of following one ship.
        if (focusCamera != null && coreTransform != null) focusCamera.Follow = coreTransform;
        // Subscribe event
        Debug.Log("[FollowerManager] Successfully Initilized all followers");
        return followerObjects;
    }
    public List<GameObject> HandleSwitchTeam()
    {
        return new List<GameObject>();
    }
    public void SwitchTo(int index)
    {
        service.SwitchTo(index);
        var newFollower = service.GetCurrentFollower();
        globalTargetPlayer = newFollower.transform;
        OnSwitch?.Invoke();
        Debug.Log($"[FollowerManager] Switching to {newFollower.GetCharacterID()}");
    }
    public IReadOnlyList<PlayerGameplayService> GetShips() => ships;

    /// <summary>Centre of the arena, where the OS core is placed.</summary>
    public Vector3 ArenaCenter
    {
        get
        {
            var p = followerSpawn != null && followerSpawn.spawnArea != null
                ? followerSpawn.spawnArea.position
                : (focusCamera != null ? focusCamera.transform.position : Vector3.zero);
            p.z = 0f;
            return p;
        }
    }

    public void AddFollower(Follower follower)
    {
        service.AddFollower(follower);
    }
    public void ResetTarget() => service.ResetTarget();
    public int GetAvailableFollower() => service.GetAvailableFollower();
    public Transform GetCurrentTarget()
    {
        return globalTargetPlayer;
    }
    public CharacterBattleState GetCurrentTargetBattleState()
    {
        return service.GetCurrentFollower().GetCharacterState();
    }
}
