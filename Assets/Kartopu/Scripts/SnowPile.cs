using UnityEngine;

/// <summary>
/// Kar yığını: içinden geçerken büyüme hızlanır. Collider'ı "Is Trigger" olmalı.
/// </summary>
[RequireComponent(typeof(Collider))]
public class SnowPile : MonoBehaviour
{
    [Tooltip("İçindeyken büyüme kaç katına çıkar.")]
    public float growthMultiplier = 6f;

    void Reset() => GetComponent<Collider>().isTrigger = true;

    void OnTriggerEnter(Collider other)
    {
        var ball = other.GetComponentInParent<SnowballController>();
        if (ball) ball.EnterSnowPile(this);
    }

    void OnTriggerExit(Collider other)
    {
        var ball = other.GetComponentInParent<SnowballController>();
        if (ball) ball.ExitSnowPile(this);
    }
}
