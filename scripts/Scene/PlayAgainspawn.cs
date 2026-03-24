using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Handles Play-Again respawns from the Game Over screen.
// If no scene instance exists, it creates a runtime listener and falls back to PlayerSpawn/SpawnPoint.
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public class PlayAgainspawn : MonoBehaviour
{
    static PlayAgainspawn _instance;

    // Global flag: set true when Play Again is clicked
    static bool _pending;
    static bool _restoreFlashlightState;
    static bool _flashlightWasOn;

    [Header("Ground Snap Settings")]
    [Tooltip("If true, will raycast down to place the player flush with the ground.")]
    [SerializeField] bool snapToGround = true;

    [Tooltip("Distance to raycast downward for ground detection.")]
    [SerializeField] float groundRayDistance = 30f;

    [Tooltip("Skin offset to keep the collider slightly above the ground after snapping.")]
    [SerializeField] float groundSkin = 0.02f;

    [Tooltip("Layers considered as ground during snap.")]
    [SerializeField] LayerMask groundLayers = ~0;

    [Tooltip("If true, freezes Y while snapping, then restores constraints after a short delay.")]
    [SerializeField] bool freezeYWhileSnapping = true;

    [Tooltip("Delay (seconds) before restoring constraints/gravity after snap.")]
    [SerializeField] float settleDelay = 0.1f;

    // Call from GameOver.Play() before loading the main scene.
    // By default, a replay starts with the flashlight off.
    public static void RequestPlayAgainSpawn(bool flashlightOnAfterRespawn = false)
    {
        EnsureInstance();
        _flashlightWasOn = flashlightOnAfterRespawn;
        _restoreFlashlightState = true;
        _pending = true;
    }

    public static void RememberFlashlightState(bool isOn)
    {
        _flashlightWasOn = isOn;
        _restoreFlashlightState = true;
    }

    static void EnsureInstance()
    {
        if (_instance != null)
            return;

        var go = new GameObject("PlayAgainspawn (Runtime)");
        _instance = go.AddComponent<PlayAgainspawn>();
        DontDestroyOnLoad(go);
    }

    static void CaptureCurrentFlashlightState()
    {
        _restoreFlashlightState = false;
        _flashlightWasOn = false;

        var player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
            player = GameObject.Find("Player");

        if (player == null)
            return;

        var mobile = player.GetComponent<MobilePlayerController>();
        if (mobile != null)
        {
            _flashlightWasOn = mobile.IsFlashlightOn;
            _restoreFlashlightState = true;
            return;
        }

        var pm = player.GetComponent<PlayerMovement>();
        if (pm != null)
        {
            _flashlightWasOn = pm.IsFlashlightOn;
            _restoreFlashlightState = true;
        }
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void Start()
    {
        // If scene is already loaded and pending, run now
        if (_pending)
            StartCoroutine(DoSpawnRoutine());
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_pending)
            StartCoroutine(DoSpawnRoutine());
    }

    IEnumerator DoSpawnRoutine()
    {
        try { InputLock.Unlock(); } catch {}

        // ensure all objects (player, colliders) are ready
        yield return null; // 1 frame

        Transform spawnTransform = ResolveSpawnTransform();
        if (spawnTransform == null)
        {
            _pending = false;
            _restoreFlashlightState = false;
            yield break;
        }

        var player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) player = GameObject.Find("Player");

        // If still not found, wait a couple more frames
        int waitFrames = 5;
        while (player == null && waitFrames-- > 0)
        {
            yield return null;
            player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
        }

        if (player == null)
        {
            // No player found; cancel request so we don't loop in future loads
            _pending = false;
            _restoreFlashlightState = false;
            yield break;
        }

        // Move player to this spawn point
        var p = player.transform.position;
        p.x = spawnTransform.position.x;
        p.y = spawnTransform.position.y;
        player.transform.position = p;

        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
        RigidbodyConstraints2D originalConstraints = rb ? rb.constraints : RigidbodyConstraints2D.None;
        float originalGravity = rb ? rb.gravityScale : 0f;

        // Compute bounds for accurate ground snap
        Bounds b = new Bounds(player.transform.position, Vector3.one * 0.5f);
        bool inited = false;
        var cols = player.GetComponentsInChildren<Collider2D>(true);
        foreach (var c in cols)
        {
            if (c == null) continue;
            if (!inited) { b = c.bounds; inited = true; }
            else b.Encapsulate(c.bounds);
        }
        if (!inited)
        {
            var c2d = player.GetComponent<Collider2D>();
            if (c2d != null) { b = c2d.bounds; inited = true; }
        }
        if (!inited)
        {
            var sr = player.GetComponentInChildren<SpriteRenderer>();
            if (sr != null) { b = sr.bounds; inited = true; }
        }
        float halfHeight = b.extents.y;

        if (rb)
        {
            rb.velocity = Vector2.zero;
            if (freezeYWhileSnapping)
                rb.constraints = originalConstraints | RigidbodyConstraints2D.FreezePositionY;
        }

        if (snapToGround)
        {
            float maxDist = Mathf.Max(0.1f, groundRayDistance) + halfHeight + 0.5f;
            Vector2 rayOrigin = new Vector2(b.center.x, b.max.y + 0.1f);
            var hit = Physics2D.Raycast(rayOrigin, Vector2.down, maxDist, groundLayers);
            if (hit.collider != null)
            {
                float newY = hit.point.y + halfHeight + groundSkin;
                var pos = player.transform.position;
                pos.y = newY;
                player.transform.position = pos;
            }
        }

        // Allow a short settle delay, then restore physics
        if (rb && freezeYWhileSnapping)
        {
            float wait = Mathf.Max(0f, settleDelay);
            if (wait > 0f)
                yield return new WaitForSecondsRealtime(wait);
            // Restore gravity and unfreeze, but ensure rotation freeze is kept as a sane default
            rb.gravityScale = originalGravity;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        }
        else if (rb)
        {
            // Ensure Rigidbody is not left frozen if we didn't freeze earlier
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        }

        // Failsafe: ensure physics and typical movement components are enabled
        if (rb)
        {
            rb.simulated = true;
            rb.velocity = new Vector2(0, Mathf.Min(0f, rb.velocity.y)); // zero horizontal, don't pop upward
            rb.angularVelocity = 0f;
        }
        var mobile = player.GetComponent<MobilePlayerController>();
        var pm = player.GetComponent<PlayerMovement>();
        if (mobile != null)
        {
            mobile.enabled = true;
            if (pm != null)
                pm.enabled = false;
        }
        else if (pm != null)
        {
            pm.enabled = true;
        }

        var anim = player.GetComponent<Animator>();
        if (anim != null)
        {
            anim.enabled = true;
            anim.Rebind();
            anim.Update(0f);
        }

        var groundDetector = player.GetComponent<GroundDetector2D>();
        if (groundDetector != null)
        {
            groundDetector.enabled = true;
            groundDetector.RefreshGroundedState();
        }

        if (_restoreFlashlightState)
            ApplyRequestedFlashlightState(player, mobile, pm, _flashlightWasOn);

        var pCols = player.GetComponentsInChildren<Collider2D>(true);
        foreach (var c in pCols) if (c != null) c.enabled = true;

        if (_restoreFlashlightState)
        {
            yield return null;
            ApplyRequestedFlashlightState(player, mobile, pm, _flashlightWasOn);
        }

        ResetJumpscareGameplayState();

        // One-shot
        _pending = false;
        _restoreFlashlightState = false;
    }

    private Transform ResolveSpawnTransform()
    {
        Transform spawnTransform = SpawnPoint.FindSpawnTransform(false);
        if (spawnTransform != null)
            return spawnTransform;

        var scene = gameObject.scene;
        bool isSceneBoundInstance = scene.IsValid() && scene.isLoaded && scene.name != "DontDestroyOnLoad";
        return isSceneBoundInstance ? transform : null;
    }

    private void ApplyRequestedFlashlightState(GameObject player, MobilePlayerController mobile, PlayerMovement pm, bool isOn)
    {
        if (mobile != null)
            mobile.SetFlashlightState(isOn);
        else if (pm != null)
            pm.SetFlashlightState(isOn);

        if (!isOn)
            ForceFlashlightVisualsOff(player);
    }

    private void ForceFlashlightVisualsOff(GameObject player)
    {
        if (player == null)
            return;

        var anim = player.GetComponent<Animator>();
        if (anim != null)
        {
            anim.SetBool("walkf", false);
            anim.SetBool("runf", false);
            anim.SetBool("idlef", false);
        }

        var unityLights = player.GetComponentsInChildren<Light>(true);
        foreach (var light in unityLights)
        {
            if (light != null)
                light.enabled = false;
        }

        var behaviours = player.GetComponentsInChildren<Behaviour>(true);
        foreach (var behaviour in behaviours)
        {
            if (behaviour == null)
                continue;

            if (behaviour.GetType().Name == "Light2D")
                behaviour.enabled = false;
        }
    }

    private void ResetJumpscareGameplayState()
    {
        try
        {
            var touches = FindSceneObjectsOfType<Touch>(true);
            foreach (var touch in touches)
            {
                if (touch == null)
                    continue;

                touch.enabled = true;
                touch.ResetForReplay();
            }
        }
        catch { }

        try
        {
            var controllers = FindSceneObjectsOfType<EnemyController>(true);
            foreach (var controller in controllers)
            {
                if (controller == null)
                    continue;

                controller.enabled = true;
                controller.ResetForReplay();
            }
        }
        catch { }

        try
        {
            var whiteGirls = FindSceneObjectsOfType<PlayerCaught>(true);
            foreach (var whiteGirl in whiteGirls)
            {
                if (whiteGirl == null)
                    continue;

                whiteGirl.enabled = true;
                whiteGirl.ResetForReplay();
            }
        }
        catch { }

        try
        {
            var whiteLadies = FindSceneObjectsOfType<ladychasing>(true);
            foreach (var whiteLady in whiteLadies)
            {
                if (whiteLady == null)
                    continue;

                whiteLady.enabled = true;
                whiteLady.ResetForReplay();
            }
        }
        catch { }

        try
        {
            var crazyDogs = FindSceneObjectsOfType<DogChasing>(true);
            foreach (var crazyDog in crazyDogs)
            {
                if (crazyDog == null)
                    continue;

                crazyDog.enabled = true;
                crazyDog.ResetForReplay();
            }
        }
        catch { }

        try
        {
            var shortMen = FindSceneObjectsOfType<shortman>(true);
            foreach (var shortMan in shortMen)
            {
                if (shortMan == null)
                    continue;

                shortMan.enabled = true;
                shortMan.ResetForReplay();
            }
        }
        catch { }

        try
        {
            var spawners = FindSceneObjectsOfType<EnemyTimerSpawn>(true);
            foreach (var spawner in spawners)
            {
                if (spawner == null)
                    continue;

                spawner.enabled = true;
                spawner.StartSpawnTimer();
            }
        }
        catch { }
    }

    private static T[] FindSceneObjectsOfType<T>(bool includeInactive) where T : Object
    {
#if UNITY_2020_1_OR_NEWER
        return Object.FindObjectsOfType<T>(includeInactive);
#else
        if (!includeInactive)
            return Object.FindObjectsOfType<T>();

        var results = new System.Collections.Generic.List<T>();
        var all = Resources.FindObjectsOfTypeAll<T>();
        foreach (var obj in all)
        {
            var comp = obj as Component;
            GameObject go = comp != null ? comp.gameObject : obj as GameObject;
            if (go == null)
                continue;

            var sc = go.scene;
            if (sc.IsValid() && sc.isLoaded)
                results.Add(obj);
        }

        return results.ToArray();
#endif
    }
}
