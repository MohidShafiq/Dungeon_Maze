
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public class GameUIManager : MonoBehaviour
{
    public PlayerStuff player;

    public GameObject deathPanel;
    public TMP_Text deathText;

    public GameObject winPanel;
    public TMP_Text winText;

    public GameObject pausePanel;
    public Button resumeButton;
    public Button pauseRestartButton;

    public int requiredCoins = 5;
    public int collectedCoins = 0;

    public Image coinFillImage;
    public TMP_Text coinCountText;

    public TMP_Text finishPrompt;
    public float promptDuration = 3f;

    public float deathRestartDelay = 5f;

    private bool isPaused = false;
    private bool deathScreenShown = false;
    private bool winScreenShown = false;

    void Start()
    {
        Time.timeScale = 1f;

        collectedCoins = 0;

        deathScreenShown = false;
        winScreenShown = false;
        isPaused = false;

        if (deathPanel != null)
            deathPanel.SetActive(false);

        if (winPanel != null)
            winPanel.SetActive(false);

        if (pausePanel != null)
            pausePanel.SetActive(false);

        if (finishPrompt != null)
            finishPrompt.gameObject.SetActive(false);

        if (resumeButton != null)
            resumeButton.onClick.AddListener(ResumeGame);

        if (pauseRestartButton != null)
            pauseRestartButton.onClick.AddListener(RestartGame);

        UpdateCoinUI();

        SetCursor(false);
    }

    void Update()
    {
        if (player != null && player.isDead && deathScreenShown == false && winScreenShown == false)
        {
            ShowDeathScreen();
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            if (deathScreenShown == false && winScreenShown == false)
            {
                if (isPaused == true)
                {
                    ResumeGame();
                }
                else
                {
                    PauseGame();
                }
            }
        }
    }

    // COINS

    public void AddCoin()
    {
        if (deathScreenShown || winScreenShown)
            return;

        collectedCoins++;

        UpdateCoinUI();

        Debug.Log("Coins: " + collectedCoins + " / " + requiredCoins);
    }

    void UpdateCoinUI()
    {
        if (coinFillImage != null)
        {
            if (requiredCoins > 0)
            {
                coinFillImage.fillAmount = (float)collectedCoins / requiredCoins;
            }
            else
            {
                coinFillImage.fillAmount = 1;
            }
        }

        if (coinCountText != null)
        {
            coinCountText.text = collectedCoins + " / " + requiredCoins;
        }
    }

    // FINISH LINE

    public void TryFinishGame()
    {
        if (deathScreenShown || winScreenShown || isPaused)
            return;

        if (collectedCoins >= requiredCoins)
        {
            PlayerWon();
        }
        else
        {
            ShowFinishPrompt();
        }
    }

    void ShowFinishPrompt()
    {
        if (finishPrompt == null)
            return;

        StopCoroutine("HideFinishPrompt");

        int coinsNeeded = requiredCoins - collectedCoins;

        finishPrompt.gameObject.SetActive(true);

        finishPrompt.text = "COLLECT MORE COINS!\n" +
                            "You need " + coinsNeeded + " more coins!";

        StartCoroutine(HideFinishPrompt());
    }

    IEnumerator HideFinishPrompt()
    {
        yield return new WaitForSeconds(promptDuration);

        if (finishPrompt != null)
        {
            finishPrompt.gameObject.SetActive(false);
        }
    }

    // CURSOR

    void SetCursor(bool showCursor)
    {
        Cursor.visible = showCursor;

        if (showCursor == true)
        {
            Cursor.lockState = CursorLockMode.None;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
        }
    }

    // DEATH

    void ShowDeathScreen()
    {
        deathScreenShown = true;
        isPaused = false;

        Time.timeScale = 0f;

        SetCursor(true);

        if (pausePanel != null)
            pausePanel.SetActive(false);

        if (winPanel != null)
            winPanel.SetActive(false);

        if (deathPanel != null)
            deathPanel.SetActive(true);

        if (deathText != null)
        {
            deathText.text = "YOU DIED";
        }

        StartCoroutine(RestartAfterDeath());
    }

    IEnumerator RestartAfterDeath()
    {
        yield return new WaitForSecondsRealtime(deathRestartDelay);

        RestartGame();
    }

    // WIN

    public void PlayerWon()
    {
        if (deathScreenShown || winScreenShown)
            return;

        if (collectedCoins < requiredCoins)
        {
            ShowFinishPrompt();
            return;
        }

        winScreenShown = true;
        isPaused = false;

        Time.timeScale = 0f;

        SetCursor(true);

        if (pausePanel != null)
            pausePanel.SetActive(false);

        if (deathPanel != null)
            deathPanel.SetActive(false);

        if (finishPrompt != null)
            finishPrompt.gameObject.SetActive(false);

        if (winPanel != null)
            winPanel.SetActive(true);

        if (winText != null)
        {
            winText.text = "YOU WON!";
        }
    }

    // PAUSE

    public void PauseGame()
    {
        if (deathScreenShown || winScreenShown)
            return;

        isPaused = true;

        Time.timeScale = 0f;

        SetCursor(true);

        if (pausePanel != null)
        {
            pausePanel.SetActive(true);
        }
    }

    // RESUME

    public void ResumeGame()
    {
        if (deathScreenShown || winScreenShown)
            return;

        isPaused = false;

        Time.timeScale = 1f;

        if (pausePanel != null)
        {
            pausePanel.SetActive(false);
        }

        SetCursor(false);
    }

    // RESTART

    public void RestartGame()
    {
        Time.timeScale = 1f;

        SetCursor(false);

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
