
using UnityEngine;

public class TrapStuff : MonoBehaviour
{
    // 0 = Hammer
    // 1 = Shuriken grinder
    // 2 = Spikes
    // 3 = Poison ball
    // 4 = Fire

    public int trapType = 0;

    [Header("VFX")]
    public GameObject boomVfx;

    [Header("ROTATION")]
    public float spinSpeed = 200f;

    [Header("HAMMER")]
    public float hammerDamage = 25f;
    public float hammerBlood = 40f;

    [Header("GRINDER")]
    public float grinderDamage = 10f;
    public float grinderBlood = 15f;
    public float grinderHitInterval = 0.5f;

    [Header("SPIKES")]
    public float spikeDamage = 30f;

    [Header("POISON BALL")]
    public float poisonAmount = 100f;

    [Header("FIRE")]
    public float fireDamage = 10f;
    public float fireHeat = 20f;
    public float fireHitInterval = 0.5f;

    float grinderTimer;
    float fireTimer;

    bool exploded;
    bool spikeHit;

    void Update()
    {
        if (trapType == 0 || trapType == 1)
        {
            transform.Rotate(
                0f, 0f, spinSpeed * Time.deltaTime
            );
        }

        grinderTimer -= Time.deltaTime;
        fireTimer -= Time.deltaTime;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;

        PlayerStuff player =
            other.GetComponentInParent<PlayerStuff>();

        if (player == null || player.isDead) return;

        // HAMMER
        if (trapType == 0)
        {
            player.Hit(hammerDamage);
            player.AddBlood(hammerBlood);
        }

        // GRINDER
        else if (trapType == 1)
        {
            DamageGrinder(player);
        }

        // SPIKES
        else if (trapType == 2)
        {
            if (spikeHit) return;

            spikeHit = true;
            player.Hit(spikeDamage);
        }

        // POISON BALL
        else if (trapType == 3)
        {
            ExplodePoison(player);
        }

        // FIRE
        else if (trapType == 4)
        {
            DamageFire(player);
        }
    }

    void OnTriggerStay(Collider other)
    {
        if (!other.CompareTag("Player")) return;

        PlayerStuff player =
            other.GetComponentInParent<PlayerStuff>();

        if (player == null || player.isDead) return;

        // GRINDER
        if (trapType == 1 && grinderTimer <= 0f)
        {
            DamageGrinder(player);
        }

        // FIRE
        if (trapType == 4 && fireTimer <= 0f)
        {
            DamageFire(player);
        }
    }

    void DamageGrinder(PlayerStuff player)
    {
        player.Hit(grinderDamage);
        player.AddBlood(grinderBlood);

        grinderTimer = grinderHitInterval;
    }

    void DamageFire(PlayerStuff player)
    {
        player.Hit(fireDamage);
        player.AddHeat(fireHeat);

        fireTimer = fireHitInterval;
    }

    // POISON EXPLOSION - ONLY ONCE
    void ExplodePoison(PlayerStuff player)
    {
        if (exploded) return;

        exploded = true;

        // Apply poison buildup once
        player.AddPoison(poisonAmount);

        // Spawn VFX once
        if (boomVfx != null)
        {
            GameObject effect = Instantiate(
                boomVfx,
                transform.position,
                Quaternion.identity
            );

            // Remove the effect after its particle duration
            ParticleSystem particles =
                effect.GetComponent<ParticleSystem>();

            if (particles != null)
            {
                Destroy(
                    effect,
                    particles.main.duration +
                    particles.main.startLifetime.constantMax
                );
            }
            else
            {
                Destroy(effect, 5f);
            }
        }

        Debug.Log("POISON BALL EXPLODED ONCE!");

        // Destroy poison ball
        Destroy(gameObject);
    }

    void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player")) return;

        if (trapType == 1)
            grinderTimer = 0f;

        if (trapType == 4)
            fireTimer = 0f;

        if (trapType == 2)
            spikeHit = false;
    }
}
