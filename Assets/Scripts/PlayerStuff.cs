
using UnityEngine;
using UnityEngine.UI;

public class PlayerStuff : MonoBehaviour
{
    // =====================================
    // HEALTH
    // =====================================

    [Header("HEALTH")]
    public float maxHp = 100f;
    public float hp = 100f;

    // =====================================
    // BLOOD LOSS
    // =====================================

    [Header("BLOOD LOSS")]
    public float blood = 0f;
    public float maxBlood = 100f;

    public float bloodDecay = 2f;
    public float hemorrhageDrain = 5f;
    public float hemorrhageDamage = 15f;

    // =====================================
    // POISON
    // =====================================

    [Header("POISON")]
    public float poison = 0f;
    public float maxPoison = 100f;

    public float poisonDecay = 3f;
    public float poisonDamage = 5f;

    // =====================================
    // FIRE / HEAT
    // =====================================

    [Header("FIRE / HEAT")]
    public float heat = 0f;
    public float maxHeat = 100f;

    public float heatDecay = 3f;
    public float burnDrain = 5f;
    public float burnDamage = 15f;

    // =====================================
    // STATUS
    // =====================================

    [Header("STATUS EFFECTS")]
    public bool isBleeding;
    public bool isPoisoned;
    public bool isBurning;
    public bool isDead;

    // =====================================
    // UI IMAGES
    // =====================================

    [Header("UI BARS")]
    public Image hpBar;
    public Image bloodBar;
    public Image poisonBar;
    public Image heatBar;

    // =====================================
    // UI GAMEOBJECTS
    // =====================================

    [Header("STATUS UI VISIBILITY")]
    public GameObject bloodBarObject;
    public GameObject poisonBarObject;
    public GameObject heatBarObject;

    // =====================================
    // START
    // =====================================

    void Start()
    {
        hp = Mathf.Clamp(hp, 0f, maxHp);

        UpdateUI();
    }

    // =====================================
    // UPDATE
    // =====================================

    void Update()
    {
        if (isDead) return;

        float delta = Time.deltaTime;

        // BLOOD DECAY
        if (!isBleeding)
        {
            blood = Mathf.MoveTowards(
                blood,
                0f,
                bloodDecay * delta
            );
        }

        // POISON DECAY
        if (!isPoisoned)
        {
            poison = Mathf.MoveTowards(
                poison,
                0f,
                poisonDecay * delta
            );
        }

        // HEAT DECAY
        if (!isBurning)
        {
            heat = Mathf.MoveTowards(
                heat,
                0f,
                heatDecay * delta
            );
        }

        // BLOOD ACTIVATION
        if (blood >= maxBlood && !isBleeding)
        {
            StartHemorrhage();
        }

        // BLOOD LOSS DAMAGE
        if (isBleeding)
        {
            blood = Mathf.MoveTowards(
                blood,
                0f,
                hemorrhageDrain * delta
            );

            Hit(hemorrhageDamage * delta);

            if (blood <= 0f)
            {
                blood = 0f;
                isBleeding = false;

                Debug.Log("HEMORRHAGE ENDED!");
            }
        }

        // POISON ACTIVATION
        if (poison >= maxPoison && !isPoisoned)
        {
            StartPoison();
        }

        // POISON DAMAGE
        if (isPoisoned)
        {
            poison = Mathf.MoveTowards(
                poison,
                0f,
                poisonDecay * delta
            );

            Hit(poisonDamage * delta);

            if (poison <= 0f)
            {
                poison = 0f;
                isPoisoned = false;

                Debug.Log("POISON ENDED!");
            }
        }

        // FIRE ACTIVATION
        if (heat >= maxHeat && !isBurning)
        {
            StartBurn();
        }

        // FIRE DAMAGE
        if (isBurning)
        {
            heat = Mathf.MoveTowards(
                heat,
                0f,
                burnDrain * delta
            );

            Hit(burnDamage * delta);

            if (heat <= 0f)
            {
                heat = 0f;
                isBurning = false;

                Debug.Log("BURNING ENDED!");
            }
        }

        // DEATH CHECK
        if (hp <= 0f)
        {
            Die();
        }

        // UPDATE UI
        UpdateUI();
    }

    // =====================================
    // HEALTH DAMAGE
    // =====================================

    public void Hit(float damage)
    {
        if (isDead) return;

        hp = Mathf.Clamp(
            hp - damage,
            0f,
            maxHp
        );

        if (hp <= 0f)
        {
            Die();
        }
    }

    public void Heal(float amount)
    {
        if (isDead) return;

        hp = Mathf.Clamp(
            hp + amount,
            0f,
            maxHp
        );
    }

    // =====================================
    // BLOOD BUILDUP
    // =====================================

    public void AddBlood(float amount)
    {
        if (isDead || isBleeding) return;

        blood = Mathf.Clamp(
            blood + amount,
            0f,
            maxBlood
        );

        Debug.Log("BLOOD BUILDUP: " + blood);

        if (blood >= maxBlood)
        {
            StartHemorrhage();
        }

        UpdateUI();
    }

    // =====================================
    // HEMORRHAGE
    // =====================================

    void StartHemorrhage()
    {
        if (isBleeding) return;

        isBleeding = true;

        Debug.Log("!!! HEMORRHAGE ACTIVATED !!!");
    }

    // =====================================
    // POISON BUILDUP
    // =====================================

    public void AddPoison(float amount)
    {
        if (isDead || isPoisoned) return;

        poison = Mathf.Clamp(
            poison + amount,
            0f,
            maxPoison
        );

        Debug.Log("POISON BUILDUP: " + poison);

        if (poison >= maxPoison)
        {
            StartPoison();
        }

        UpdateUI();
    }

    // =====================================
    // POISON ACTIVATION
    // =====================================

    void StartPoison()
    {
        if (isPoisoned) return;

        isPoisoned = true;

        Debug.Log("!!! PLAYER POISONED !!!");
    }

    // =====================================
    // HEAT BUILDUP
    // =====================================

    public void AddHeat(float amount)
    {
        if (isDead || isBurning) return;

        heat = Mathf.Clamp(
            heat + amount,
            0f,
            maxHeat
        );

        Debug.Log("HEAT BUILDUP: " + heat);

        if (heat >= maxHeat)
        {
            StartBurn();
        }

        UpdateUI();
    }

    // =====================================
    // BURN ACTIVATION
    // =====================================

    void StartBurn()
    {
        if (isBurning) return;

        isBurning = true;

        Debug.Log("!!! PLAYER BURNING !!!");
    }

    // =====================================
    // UPDATE UI
    // =====================================

    void UpdateUI()
    {
        // HEALTH BAR ALWAYS VISIBLE
        if (hpBar != null && maxHp > 0f)
        {
            hpBar.fillAmount = hp / maxHp;
        }

        // BLOOD BAR
        if (bloodBar != null && maxBlood > 0f)
        {
            bloodBar.fillAmount = blood / maxBlood;
        }

        // POISON BAR
        if (poisonBar != null && maxPoison > 0f)
        {
            poisonBar.fillAmount = poison / maxPoison;
        }

        // HEAT BAR
        if (heatBar != null && maxHeat > 0f)
        {
            heatBar.fillAmount = heat / maxHeat;
        }

        // STATUS BAR VISIBILITY
        UpdateStatusUIVisibility();
    }

    // =====================================
    // SHOW / HIDE STATUS BARS
    // =====================================

    void UpdateStatusUIVisibility()
    {
        if (bloodBarObject != null)
        {
            bloodBarObject.SetActive(blood > 0f);
        }

        if (poisonBarObject != null)
        {
            poisonBarObject.SetActive(poison > 0f);
        }

        if (heatBarObject != null)
        {
            heatBarObject.SetActive(heat > 0f);
        }
    }

    // =====================================
    // DEATH
    // =====================================

    void Die()
    {
        if (isDead) return;

        isDead = true;
        hp = 0f;

        isBleeding = false;
        isPoisoned = false;
        isBurning = false;

        Debug.Log("PLAYER DIED!");

        UpdateUI();
    }
}
