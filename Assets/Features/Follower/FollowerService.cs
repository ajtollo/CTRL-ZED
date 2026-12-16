using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
[Serializable]
public class FollowerService
{
    [Header("Followers")]
    [SerializeField] private List<Follower> followers = new();
    [SerializeField] private int currentIndex = 0;

    public event Action OnFollowerSwitch;
    public void Initialize(List<Follower> followers)
    {
        SetFollowers(followers);
    }

    public void AddFollower(Follower follower)
    {
        followers.Add(follower);
    }

    public void SetFollowers(List<Follower> newFollowers)
    {
        followers = newFollowers;
        foreach (var f in followers)
        {
            var x = f.gameObject.GetComponent<PlayerGameplayService>();
            x.SetInputEnabled(false);
        }
    }

    public void SwitchTo(int index)
    {
        if (index < 0 || index >= followers.Count)
        {
            Debug.LogWarning("[FollowerService] Index out of range");
            return;
        }

        if (IsDead(index))
        {
            Debug.LogWarning("[FollowerService] Target follower is dead");
            return;
        }
        // Update Target
        for (int i = 0; i < followers.Count; i++)
        {
            var isActive = i == index;
            var pgs = followers[i].GetComponent<PlayerGameplayService>();
            var follower = followers[i];

            // If dead, ensure they don't follow anyone
            if (IsDead(i))
            {
                follower.SetTarget(null);
            }
            else
            {
                follower.SetTarget(!isActive ? followers[index].transform : null);
            }

            if (pgs != null)
            {
                pgs.SetInputEnabled(isActive);
            }
        }

        currentIndex = index;
        OnFollowerSwitch?.Invoke();
        Debug.Log($"[FollowerService] Switched to follower {index + 1}");
    }
    public int GetAvailableFollower()
    {
        for (int i = 0; i < followers.Count; i++)
        {
            if (!IsDead(i)) return i;
        }
        return -1;
    }
    public PlayerGameplayService GetCurrentFollower() => followers[currentIndex].GetComponent<PlayerGameplayService>();

    public bool IsDead(int index)
    {
        return followers[index].GetComponent<PlayerGameplayService>().IsDead();
    }

    public void ResetTarget()
    {
        currentIndex = -1;
        OnFollowerSwitch?.Invoke();
    }
}
