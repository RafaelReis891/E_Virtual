using System;
using System.Collections;
using System.Reflection;
using Michsky.UI.Shift;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// BotaoPularIntro - pula a cinematica inicial da CenaArena.
//
// Sem editar cena nem prefab e sem campos no Inspector: cria-se sozinho no sceneLoaded da "CenaArena"
// (igual ao IntroCameraHold), mas SO se a camera da intro ("CameraView (1)") estiver ativa.
//
// PC: mostra uma dica (nao clicavel) num retangulo arredondado embaixo no centro:
//     "Aperte Espa\u00e7o para pular a introdu\u00e7\u00e3o" (EN: "Press Space to skip the intro"). Apertar Espaco pula.
//     O cursor NAO e liberado.
// Celular (MobileInput.Ativo): botao "Pular Introdu\u00e7\u00e3o" (EN: "Skip Intro") tocavel, embaixo no centro, acima da
//     area dos joysticks. Enquanto aparece, MobileInput.ControlesVisiveis = false (depois volta ao valor anterior).
//
// A UI some sozinha quando: a camera da intro e desligada, o Animator da intro fica com speed 0 (fim/parada),
// ou FadeIn / Trigger_FadeinWhite ficam ativos (o fim da intro comecou).
//
// Ao pular (uma unica vez, com trava contra duplo disparo):
//  1. IntroCameraHold.Cancelar(cena)  -> cancela a parada de 3 s do fim da intro.
//  2. Devolve o PlayerCapsule para a posicao/rotacao do inicio da cena, se ele mexeu (CharacterController off/on),
//     e limpa o pulo pendente do StarterAssetsInputs (Espaco tambem e a tecla de pular do jogador).
//  3. Liga o Trigger_FadeinWhite e invoca o _OnTriggerEnter igual ao IntroCameraHold.DispararEventos:
//     FadeIn branco -> TimedEvent 1 s -> Player_Things, FadeOut, StartAnfitrian_1 (Anfitria dando boas-vindas).
//  4. Se a cadeia nao rodar em timer + 0,5 s, executa o fim direto (mesmo fallback do IntroCameraHold).
// Se algo nao for achado, nao faz nada e loga com o prefixo [Emuseu].
public sealed class BotaoPularIntro : MonoBehaviour
{
    const string NomeCena = "CenaArena";
    const string NomeCameraPreferida = "CameraView (1)";
    const string NomeTrigger = "Trigger_FadeinWhite";
    const string NomeFadeIn = "FadeIn";
    const string NomePlayer = "PlayerCapsule";
    const string Log = "[Emuseu] BotaoPularIntro: ";

    // Entre os controles de toque (900) e a ajuda (950) do MobileAjuda.
    const int OrdemCanvas = 920;

    // Layout (unidades do canvas 1920x1080, a partir do centro-baixo da tela)
    const float MargemBaixoPC = 60f;
    // Joysticks: centro a 250 do fundo + raio 130 = 380. O botao do celular fica acima disso com folga.
    const float MargemBaixoMobile = 410f;
    static readonly Vector2 TamanhoPC = new Vector2(900f, 84f);
    static readonly Vector2 TamanhoMobile = new Vector2(600f, 120f);
    const float FonteMaxPC = 40f;
    const float FonteMaxMobile = 56f;

    static readonly Color CorFundo = new Color(0f, 0f, 0f, 0.6f);
    static readonly Color CorTexto = Color.white;

    // ---------- instalacao automatica ----------
    static bool assinado;
    static BotaoPularIntro atual;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Resetar() { assinado = false; atual = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Assinar()
    {
        if (assinado) return;
        assinado = true;
        SceneManager.sceneLoaded -= AoCarregarCena;
        SceneManager.sceneLoaded += AoCarregarCena;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void VerificarCenaAtiva()
    {
        Scene s = SceneManager.GetActiveScene();
        if (s.IsValid() && s.isLoaded) AoCarregarCena(s, LoadSceneMode.Single);
    }

    static void AoCarregarCena(Scene cena, LoadSceneMode modo)
    {
        if (cena.name != NomeCena) return;
        if (atual != null && atual.gameObject.scene == cena) return; // ja existe

        var go = new GameObject("BotaoPularIntro");
        SceneManager.MoveGameObjectToScene(go, cena);
        atual = go.AddComponent<BotaoPularIntro>();
    }

    // ---------- instancia ----------
    Scene cena;
    GameObject cameraGo;
    Animator animator;
    Collider cameraCol;
    GameObject triggerGo;
    TriggerEvent triggerEvent;
    TimedEvent timedFim;
    GameObject fadeInGo;
    bool triggerInicialAtivo;
    bool fadeInInicialAtivo;

    Transform player;
    Vector3 posInicial;
    Quaternion rotInicial;
    StarterAssets.StarterAssetsInputs entradas;

    // UI
    GameObject canvasGo;
    RectTransform caixa;
    Image fundo;
    TextMeshProUGUI texto;
    Button botao;
    Sprite spriteArredondado;
    TMP_FontAsset fonte;
    bool fonteJaNegrito;

    bool modoMobile;
    bool modoIngles;
    bool pulou;       // trava contra duplo disparo
    bool encerrado;
    bool controlesMudados;
    bool controlesAntes;

    void Start()
    {
        cena = gameObject.scene;

        cameraGo = AcharCamera(cena, out animator);
        if (cameraGo == null)
        {
            Debug.Log(Log + "camera da intro nao esta ativa - nada a fazer");
            Destroy(gameObject);
            return;
        }
        cameraCol = cameraGo.GetComponent<Collider>();

        triggerGo = Achar(cena, NomeTrigger);
        if (triggerGo != null)
        {
            triggerEvent = triggerGo.GetComponent<TriggerEvent>();
            timedFim = AcharTimedFim(triggerGo);
            triggerInicialAtivo = triggerGo.activeInHierarchy;
        }
        else Debug.LogWarning(Log + "nao achei " + NomeTrigger + " (o fim da intro vai usar so o fallback)");

        fadeInGo = Achar(cena, NomeFadeIn);
        fadeInInicialAtivo = fadeInGo != null && fadeInGo.activeInHierarchy;
        if (triggerInicialAtivo || fadeInInicialAtivo)
            Debug.LogWarning(Log + "FadeIn/Trigger ja estavam ativos no inicio - so a camera/Animator vao esconder a UI");

        GameObject p = Achar(cena, NomePlayer);
        if (p != null)
        {
            player = p.transform;
            posInicial = player.position;
            rotInicial = player.rotation;
            entradas = p.GetComponent<StarterAssets.StarterAssetsInputs>();
        }
        else Debug.LogWarning(Log + "nao achei " + NomePlayer + " (a posicao do player nao sera restaurada)");

        try { ConstruirUI(); }
        catch (Exception e)
        {
            Debug.LogException(e);
            Debug.LogError(Log + "falha ao criar a UI - desligado");
            Destroy(gameObject);
            return;
        }
        AtualizarModo();
        Debug.Log(Log + "ativo (" + (modoMobile ? "celular: botao" : "PC: dica + Espaco") + ")");
    }

    void Update()
    {
        if (encerrado || pulou) return;

        string motivo;
        if (DeveEsconder(out motivo)) { Encerrar(motivo); return; }

        if (modoMobile != LerMobile() || modoIngles != Idioma.Ingles) AtualizarModo();

        if (modoMobile)
        {
            // Plano B caso nao exista EventSystem / o Button nao receba o toque
            Vector2 pos;
            if (TocouAgora(out pos) && RectTransformUtility.RectangleContainsScreenPoint(caixa, pos, null))
                Pular("toque");
        }
        else if (EspacoApertado())
        {
            Pular("Espaco");
        }
    }

    // ---------- quando esconder ----------
    bool DeveEsconder(out string motivo)
    {
        motivo = null;
        if (cameraGo == null || !cameraGo.activeInHierarchy) { motivo = "camera da intro desligada"; return true; }
        if (animator != null && animator.isActiveAndEnabled && animator.speed <= 0f) { motivo = "Animator da intro parou (speed 0)"; return true; }
        if (fadeInGo != null && !fadeInInicialAtivo && fadeInGo.activeInHierarchy) { motivo = "FadeIn ativo (fim da intro)"; return true; }
        if (triggerGo != null && !triggerInicialAtivo && triggerGo.activeInHierarchy) { motivo = NomeTrigger + " ativo (fim da intro)"; return true; }
        return false;
    }

    void Encerrar(string motivo)
    {
        if (encerrado) return;
        encerrado = true;
        Debug.Log(Log + "encerrado: " + motivo);
        EsconderUI();
        Destroy(gameObject);
    }

    // ---------- pular ----------
    void Pular(string origem)
    {
        if (pulou || encerrado) return; // trava contra duplo disparo
        pulou = true;
        Debug.Log(Log + "pulando a intro (" + origem + ")");

        EsconderUI();

        try { IntroCameraHold.Cancelar(cena); }
        catch (Exception e) { Debug.LogException(e); }

        RestaurarPlayer();
        LimparPulo();

        float espera = DispararFimDaIntro();
        StartCoroutine(ConferirFim(espera));
    }

    // Devolve o player ao ponto inicial se ele mexeu durante a intro.
    void RestaurarPlayer()
    {
        if (player == null) return;
        bool mexeu = (player.position - posInicial).sqrMagnitude > 1e-4f || Quaternion.Angle(player.rotation, rotInicial) > 0.1f;
        if (!mexeu) return;

        CharacterController cc = player.GetComponent<CharacterController>();
        bool tinhaCC = cc != null && cc.enabled;
        if (tinhaCC) cc.enabled = false;
        player.SetPositionAndRotation(posInicial, rotInicial);
        if (tinhaCC) cc.enabled = true;
        Debug.Log(Log + "player devolvido ao ponto inicial");
    }

    // Espaco tambem e o pulo do StarterAssets: nao deixa um pulo pendente.
    void LimparPulo()
    {
        if (entradas == null) entradas = FindFirstObjectByType<StarterAssets.StarterAssetsInputs>(FindObjectsInactive.Include);
        if (entradas == null) return;
        entradas.JumpInput(false);
    }

    // Mesmo que IntroCameraHold.DispararEventos. Retorna os segundos da cadeia (timer do TimedEvent).
    float DispararFimDaIntro()
    {
        float timer = timedFim != null ? Mathf.Max(0f, timedFim.timer) : 1f;

        if (triggerGo != null && !triggerGo.activeSelf)
        {
            Debug.Log(Log + NomeTrigger + " estava inativo - ligando para rodar os eventos");
            triggerGo.SetActive(true);
        }

        if (triggerEvent != null && triggerGo != null && triggerGo.activeInHierarchy && triggerEvent._OnTriggerEnter != null)
        {
            if (triggerEvent.playOnce)
            {
                FieldInfo f = typeof(TriggerEvent).GetField("hasTriggered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null) f.SetValue(triggerEvent, true);
            }
            Debug.Log(Log + "disparando o fim da intro (" + NomeTrigger + "._OnTriggerEnter)");
            try { triggerEvent._OnTriggerEnter.Invoke(cameraCol); }
            catch (Exception e) { Debug.LogException(e); }

            // garante o TimedEvent de 1 s contando (caso o evento nao o tenha ligado)
            if (timedFim != null && !timedFim.enabled) timedFim.enabled = true;
        }
        else
        {
            Debug.LogWarning(Log + "sem TriggerEvent utilizavel - ligando FadeIn direto");
        }

        // o FadeIn tem que aparecer de qualquer jeito
        if (fadeInGo != null && !fadeInGo.activeSelf) fadeInGo.SetActive(true);
        return timer;
    }

    IEnumerator ConferirFim(float espera)
    {
        yield return null;
        LimparPulo(); // 1 frame depois: garante que o Espaco nao virou pulo

        float limite = Time.time + espera + 0.5f;
        while (Time.time < limite)
        {
            if (cameraGo == null || !cameraGo.activeInHierarchy) { Concluir("concluido pela cadeia do " + NomeTrigger); yield break; }
            yield return null;
        }
        Debug.LogWarning(Log + "a cadeia do TimedEvent nao rodou em " + espera.ToString("0.0") + "s - executando o fim direto (fallback)");
        FimDireto();
        Concluir("concluido pelo fallback");
    }

    void Concluir(string motivo)
    {
        encerrado = true;
        Debug.Log(Log + motivo);
        Destroy(gameObject);
    }

    // Mesmo resultado do timerAction do TimedEvent de 1 s (igual ao IntroCameraHold.FimDireto)
    void FimDireto()
    {
        if (timedFim != null && timedFim.timerAction != null && timedFim.timerAction.GetPersistentEventCount() > 0)
        {
            try { timedFim.timerAction.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
        }
        else
        {
            Ligar("Player_Things", true);
            Ligar(NomeTrigger, false);
            Ligar(NomeFadeIn, false);
            Ligar("FadeOut", true);
            Ligar("StartAnfitrian_1", true);
        }
        if (cameraGo != null && cameraGo.activeSelf) cameraGo.SetActive(false);
    }

    void Ligar(string nome, bool ativo)
    {
        GameObject go = Achar(cena, nome);
        if (go != null) go.SetActive(ativo);
        else Debug.LogWarning(Log + "nao achei " + nome);
    }

    // ---------- entrada ----------
    static bool LerMobile()
    {
        return MobileInput.Ativo;
    }

    static bool EspacoApertado()
    {
        if (StarterAssets.StarterAssetsInputs.GamePaused) return false; // pausa do site
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null) return kb.spaceKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        try { return Input.GetKeyDown(KeyCode.Space); }
        catch (InvalidOperationException) { return false; }
#else
        return false;
#endif
    }

    static bool TocouAgora(out Vector2 pos)
    {
        pos = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Touchscreen ts = UnityEngine.InputSystem.Touchscreen.current;
        if (ts != null && ts.primaryTouch.press.wasPressedThisFrame)
        {
            pos = ts.primaryTouch.position.ReadValue();
            return true;
        }
        UnityEngine.InputSystem.Mouse ms = UnityEngine.InputSystem.Mouse.current;
        if (ms != null && ms.leftButton.wasPressedThisFrame)
        {
            pos = ms.position.ReadValue();
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        try
        {
            if (Input.touchCount > 0)
            {
                Touch t = Input.GetTouch(0);
                if (t.phase == TouchPhase.Began) { pos = t.position; return true; }
            }
            else if (Input.GetMouseButtonDown(0))
            {
                Vector3 mp = Input.mousePosition;
                pos = new Vector2(mp.x, mp.y);
                return true;
            }
        }
        catch (InvalidOperationException) { }
#endif
        return false;
    }

    // ---------- UI ----------
    void ConstruirUI()
    {
        spriteArredondado = CriarSpriteArredondado(96, 28);
        fonte = AcharFonte(out fonteJaNegrito);

        canvasGo = new GameObject("BotaoPularIntroCanvas", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = OrdemCanvas;
        var cs = canvasGo.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920f, 1080f);
        cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        cs.matchWidthOrHeight = 0.5f; // mesma escala do MobileTouchControls / MobileAjuda
        canvasGo.AddComponent<GraphicRaycaster>();
        // Nao cria EventSystem: o da cena (Player_Things) atende o botao no celular.

        var goCaixa = new GameObject("Caixa", typeof(RectTransform));
        goCaixa.transform.SetParent(canvasGo.transform, false);
        caixa = (RectTransform)goCaixa.transform;
        caixa.anchorMin = caixa.anchorMax = new Vector2(0.5f, 0f);
        caixa.pivot = new Vector2(0.5f, 0f);
        fundo = goCaixa.AddComponent<Image>();
        fundo.sprite = spriteArredondado;
        fundo.type = Image.Type.Sliced;
        fundo.preserveAspect = false;
        fundo.color = CorFundo;
        fundo.raycastTarget = false;

        botao = goCaixa.AddComponent<Button>();
        botao.targetGraphic = fundo;
        botao.transition = Selectable.Transition.None;
        botao.onClick.AddListener(() => Pular("toque"));

        var goTexto = new GameObject("Texto", typeof(RectTransform));
        goTexto.transform.SetParent(caixa, false);
        texto = goTexto.AddComponent<TextMeshProUGUI>();
        if (fonte != null) texto.font = fonte;
        if (!fonteJaNegrito) texto.fontStyle = FontStyles.Bold;
        texto.color = CorTexto;
        texto.alignment = TextAlignmentOptions.Center;
        texto.textWrappingMode = TextWrappingModes.NoWrap;
        texto.overflowMode = TextOverflowModes.Overflow;
        texto.enableAutoSizing = true;
        texto.fontSizeMin = 12f;
        texto.raycastTarget = false;
        var rt = texto.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(30f, 8f);
        rt.offsetMax = new Vector2(-30f, -8f);
    }

    // Ajusta texto, tamanho e interatividade conforme PC/celular e idioma.
    void AtualizarModo()
    {
        modoMobile = LerMobile();
        modoIngles = Idioma.Ingles;

        if (modoMobile)
        {
            texto.text = modoIngles ? "Skip Intro" : "Pular Introdu\u00e7\u00e3o";
            texto.fontSizeMax = FonteMaxMobile;
            caixa.sizeDelta = TamanhoMobile;
            caixa.anchoredPosition = new Vector2(0f, MargemBaixoMobile);
            fundo.raycastTarget = true;
            botao.interactable = true;
            AplicarControles(true);
        }
        else
        {
            texto.text = modoIngles ? "Press Space to skip the intro" : "Aperte Espa\u00e7o para pular a introdu\u00e7\u00e3o";
            texto.fontSizeMax = FonteMaxPC;
            caixa.sizeDelta = TamanhoPC;
            caixa.anchoredPosition = new Vector2(0f, MargemBaixoPC);
            fundo.raycastTarget = false; // dica: nao clicavel
            botao.interactable = false;
            AplicarControles(false);
        }
    }

    // Esconde os joysticks enquanto o botao do celular esta na tela; depois volta ao valor anterior.
    void AplicarControles(bool esconder)
    {
        if (esconder)
        {
            if (!controlesMudados) { controlesAntes = MobileInput.ControlesVisiveis; controlesMudados = true; }
            MobileInput.ControlesVisiveis = false;
        }
        else if (controlesMudados)
        {
            MobileInput.ControlesVisiveis = controlesAntes;
            controlesMudados = false;
        }
    }

    void EsconderUI()
    {
        AplicarControles(false);
        if (canvasGo != null) canvasGo.SetActive(false);
    }

    void OnDestroy()
    {
        AplicarControles(false);
        if (atual == this) atual = null;
        if (spriteArredondado != null)
        {
            if (spriteArredondado.texture != null) Destroy(spriteArredondado.texture);
            Destroy(spriteArredondado);
        }
    }

    // ---------- busca ----------
    static GameObject AcharCamera(Scene cena, out Animator anim)
    {
        anim = null;
        GameObject pref = Achar(cena, NomeCameraPreferida);
        if (pref != null && pref.activeInHierarchy)
        {
            anim = pref.GetComponent<Animator>();
            return pref;
        }
        foreach (GameObject root in cena.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.gameObject.activeInHierarchy && IntroCameraHold.EhCameraIntro(t.gameObject))
                {
                    anim = t.GetComponent<Animator>();
                    return t.gameObject;
                }
        return null;
    }

    static GameObject Achar(Scene cena, string nome)
    {
        foreach (GameObject root in cena.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == nome) return t.gameObject;
        return null;
    }

    // O TimedEvent do trigger com mais chamadas no timerAction (o de 1 s) - igual ao IntroCameraHold
    static TimedEvent AcharTimedFim(GameObject go)
    {
        TimedEvent melhor = null;
        int maior = 0;
        foreach (TimedEvent te in go.GetComponents<TimedEvent>())
        {
            int n = te.timerAction != null ? te.timerAction.GetPersistentEventCount() : 0;
            if (n > maior) { maior = n; melhor = te; }
        }
        return melhor;
    }

    // Procura a Barlow ja carregada no jogo (igual ao MobileAjuda). Prefere a Bold; se nao achar,
    // usa a Regular e o estilo Bold do TMP. null = fonte padrao do TextMeshPro.
    static TMP_FontAsset AcharFonte(out bool jaNegrito)
    {
        jaNegrito = false;
        TMP_FontAsset melhor = null;
        int nota = 0;
        try
        {
            foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (f == null) continue;
                string n = f.name;
                int v = 0;
                bool comum = !n.Contains("Condensed") && !n.Contains("Italic");
                if (n == "Barlow-Bold SDF") v = 6;
                else if (n.StartsWith("Barlow-Bold") && comum) v = 5;
                else if (n == "Barlow-Regular SDF") v = 4;
                else if (n.StartsWith("Barlow-Regular")) v = 3;
                else if (n.StartsWith("Barlow") && comum) v = 2;
                if (v > nota) { nota = v; melhor = f; jaNegrito = v >= 5; }
            }
        }
        catch (Exception) { melhor = null; jaNegrito = false; }
        return melhor;
    }

    // Retangulo de cantos redondos (9-slice) - mesma ideia do MobileAjuda.CriarSpriteArredondado
    static Sprite CriarSpriteArredondado(int tam, int raio)
    {
        var tex = new Texture2D(tam, tam, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.name = "BotaoPularIntro_Arredondado";
        var px = new Color32[tam * tam];
        for (int y = 0; y < tam; y++)
        {
            for (int x = 0; x < tam; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, raio, tam - raio);
                float cy = Mathf.Clamp(y + 0.5f, raio, tam - raio);
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(raio - d + 0.5f);
                px[y * tam + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        float b = raio + 2f;
        return Sprite.Create(tex, new Rect(0f, 0f, tam, tam), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }
}