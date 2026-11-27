using UnityEngine;
using FMOD.Studio; // Wymagane dla PLAYBACK_STATE
using FMODUnity;   // Wymagane dla RuntimeManager

public class spell_cast_new : MonoBehaviour
{
    // --- KONFIGURACJA ZAKLĘCIA (WIZUALNA I FIZYCZNA) ---
    public GameObject spellPrefab;          // Jeden prefab: ogień w ręce i lecący fireball
    public Transform spellSpawnPoint;
    public float spellShootForce = 20f;
    public float fireAppearDuration = 0.2f; // Jak szybko ogień ma się wyłonić (skalowanie 0 -> 1)

    [Header("Efekty Ładowania (Eoka)")]
    public GameObject sparkPrefab;          // Prefab particli iskier (bez Loopa)
    public int sparkCount = 3;              // Liczba iskier (1. od razu, 2. po 1s, 3. po 2s)
    public float sparkInterval = 1f;        // Odstęp czasowy między iskrami (w sekundach)
    public float sparkLifetime = 1.5f;      // Po jakim czasie obiekt iskry ma zostać usunięty

    // --- ZMIENNE PRYWATNE (STAN) ---
    private float chargeTimer = 0f;
    private float nextSparkTime = 0f;
    private int sparksEmitted = 0;
    private SpellState currentState = SpellState.Idle;

    // Referencje i animacja pojawiania się zaklęcia
    private GameObject currentSpellInstance;
    private Rigidbody currentSpellRb;
    private Collider currentSpellCollider;
    private Vector3 spellTargetScale = Vector3.one;
    private float fireAppearTimer = 0f;

    // --- INTEGRACJA AUDIO FMOD ---
    private AudioSystem audioSystem;
    private PLAYBACK_STATE audioPbState;
    private const string STOPPED_STATE = "STOPPED";
    private bool isAudioInitialized = false; // FLAGA BEZPIECZEŃSTWA

    enum SpellState
    {
        Idle,
        Charging,
        Holding
    }

    void Awake()
    {
        // 1. POBIERANIE AUDIO SYSTEM
        audioSystem = FindObjectOfType<AudioSystem>();

        if (audioSystem == null)
        {
            Debug.LogWarning("POMOCNIK: Wymagany skrypt AudioSystem nie został znaleziony na scenie. Kontynuuję bez audio.");
            return;
        }

        // 2. TWORZENIE INSTANCJI DŹWIĘKU
        if (!string.IsNullOrEmpty(audioSystem.spellEvent.Path))
        {
            audioSystem.SpellSound = RuntimeManager.CreateInstance(audioSystem.spellEvent);
            isAudioInitialized = true;
        }
        else
        {
            Debug.LogWarning("POMOCNIK: Brak przypisanego FMOD Eventu dla zaklęcia lub Event jest niepoprawny. Kontynuuję bez audio.");
        }
    }

    void Update()
    {
        switch (currentState)
        {
            case SpellState.Idle:
                HandleIdleState();
                break;
            case SpellState.Charging:
                HandleChargingState();
                break;
            case SpellState.Holding:
                HandleHoldingState();
                break;
        }

        // Aktualizacja atrybutów 3D dla dźwięku
        if (isAudioInitialized)
            audioSystem.SpellSound.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(transform));
    }

    void HandleIdleState()
    {
        if (Input.GetMouseButtonDown(0))
        {
            bool shouldStartCharging = true;

            if (isAudioInitialized)
            {
                audioSystem.SpellSound.getPlaybackState(out audioPbState);

                if (audioPbState.ToString() != STOPPED_STATE)
                {
                    shouldStartCharging = false;
                }
            }

            if (shouldStartCharging)
            {
                chargeTimer = 0f;
                sparksEmitted = 0;
                nextSparkTime = sparkInterval;
                currentState = SpellState.Charging;

                // 1. iskra od razu przy kliknięciu
                SpawnSpark();

                // --- LOGIKA AUDIO: ODPALENIE DŹWIĘKU ---
                if (isAudioInitialized)
                    audioSystem.SpellCast();

                if (sparksEmitted >= sparkCount)
                {
                    EnterHoldingState();
                }
            }
        }
    }

    void HandleChargingState()
    {
        if (Input.GetMouseButton(0))
        {
            chargeTimer += Time.deltaTime;

            if (chargeTimer >= nextSparkTime)
            {
                SpawnSpark();
                nextSparkTime += sparkInterval;

                if (sparksEmitted >= sparkCount)
                {
                    EnterHoldingState();
                }
            }
        }

        // Puszczenie LPM przed pojawieniem się ognia = anulowanie
        if (Input.GetMouseButtonUp(0))
        {
            CancelSpell();

            if (isAudioInitialized)
            {
                audioSystem.SpellCancel();
                audioSystem.SpellRelease();
            }

            chargeTimer = 0f;
            currentState = SpellState.Idle;
        }

        // Anulowanie przez PPM
        if (Input.GetMouseButtonDown(1))
        {
            CancelSpell();

            if (isAudioInitialized)
            {
                audioSystem.SpellCancel();
                audioSystem.SpellRelease();
            }

            chargeTimer = 0f;
            currentState = SpellState.Idle;
        }
    }

    void EnterHoldingState()
    {
        currentState = SpellState.Holding;
        SpawnSpell();
    }

    void HandleHoldingState()
    {
        UpdateFireAppearScale();

        if (Input.GetMouseButtonUp(0))
        {
            FireSpell();

            if (isAudioInitialized)
                audioSystem.SpellRelease();

            chargeTimer = 0f;
            currentState = SpellState.Idle;
        }

        if (Input.GetMouseButtonDown(1))
        {
            CancelSpell();

            if (isAudioInitialized)
            {
                audioSystem.SpellCancel();
                audioSystem.SpellRelease();
            }

            chargeTimer = 0f;
            currentState = SpellState.Idle;
        }
    }

    void SpawnSpark()
    {
        sparksEmitted++;
        if (sparkPrefab == null || spellSpawnPoint == null) return;

        GameObject spark = Instantiate(sparkPrefab, spellSpawnPoint.position, spellSpawnPoint.rotation);
        Destroy(spark, sparkLifetime);
    }

    void SpawnSpell()
    {
        if (spellPrefab == null || spellSpawnPoint == null) return;

        currentSpellInstance = Instantiate(spellPrefab, spellSpawnPoint.position, spellSpawnPoint.rotation);
        
        // Podpinamy pod spellSpawnPoint, żeby zaklęcie płynnie podążało za dłonią bez drgań
        currentSpellInstance.transform.SetParent(spellSpawnPoint, true);

        currentSpellRb = currentSpellInstance.GetComponentInChildren<Rigidbody>();
        if (currentSpellRb != null)
            currentSpellRb.isKinematic = true;

        // Wyłączamy collider na czas trzymania w ręce
        currentSpellCollider = currentSpellInstance.GetComponentInChildren<Collider>();
        if (currentSpellCollider != null)
            currentSpellCollider.enabled = false;

        spellTargetScale = currentSpellInstance.transform.localScale;
        currentSpellInstance.transform.localScale = Vector3.zero;
        fireAppearTimer = 0f;
    }

    void UpdateFireAppearScale()
    {
        if (currentSpellInstance == null) return;

        if (fireAppearTimer < fireAppearDuration)
        {
            fireAppearTimer += Time.deltaTime;
            float t = Mathf.Clamp01(fireAppearTimer / fireAppearDuration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            currentSpellInstance.transform.localScale = Vector3.Lerp(Vector3.zero, spellTargetScale, smoothT);
        }
    }

    void FireSpell()
    {
        if (currentSpellInstance == null) return;

        currentSpellInstance.transform.localScale = spellTargetScale;

        // Odpinamy od dłoni przed wystrzeleniem
        currentSpellInstance.transform.SetParent(null, true);

        if (currentSpellCollider != null)
            currentSpellCollider.enabled = true;

        if (currentSpellRb != null)
        {
            currentSpellRb.isKinematic = false;
            Vector3 shootDir = spellSpawnPoint != null ? spellSpawnPoint.forward : transform.forward;
            currentSpellRb.linearVelocity = shootDir * spellShootForce;
        }

        currentSpellInstance = null;
        currentSpellRb = null;
        currentSpellCollider = null;
    }

    void CancelSpell()
    {
        if (currentSpellInstance != null)
        {
            Destroy(currentSpellInstance);
            currentSpellInstance = null;
            currentSpellRb = null;
            currentSpellCollider = null;
        }
    }
}