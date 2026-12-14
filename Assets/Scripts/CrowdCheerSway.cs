using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Liga a comemoracao da torcida ao shader E_Virtual/CrowdSway, sem editar a cena nem os scripts existentes.
/// Nasce sozinho em qualquer cena que tenha um CrowdCheerSequencer. Descobre que esta comemorando olhando
/// qual textura o sequencer aplicou (nome terminando em 5, 6 ou 7: CrowdTeste_Frame5/6/7) e publica o
/// global de shader _CrowdCheer (0..1, suavizado).
/// </summary>
[DisallowMultipleComponent]
public class CrowdCheerSway : MonoBehaviour
{
	private static readonly int CheerId = Shader.PropertyToID("_CrowdCheer");
	private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

	private Renderer targetRenderer;
	private MaterialPropertyBlock block;
	private float cheer;
	private float checkTimer;
	private bool cheering;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Bootstrap()
	{
		SceneManager.sceneLoaded += (scene, mode) => Spawn();
		Spawn();
	}

	private static void Spawn()
	{
		if (FindAnyObjectByType<CrowdCheerSequencer>() == null)
			return;
		if (FindAnyObjectByType<CrowdCheerSway>() != null)
			return;
		new GameObject("CrowdCheerSway").AddComponent<CrowdCheerSway>();
	}

	private void Start()
	{
		CrowdCheerSequencer seq = FindAnyObjectByType<CrowdCheerSequencer>();
		if (seq != null)
			targetRenderer = seq.GetComponent<Renderer>();
		block = new MaterialPropertyBlock();
	}

	private void Update()
	{
		checkTimer -= Time.deltaTime;
		if (checkTimer <= 0f)
		{
			checkTimer = 0.1f;
			cheering = IsCheerFrame();
		}

		cheer = Mathf.MoveTowards(cheer, cheering ? 1f : 0f, Time.deltaTime * 5f);
		Shader.SetGlobalFloat(CheerId, cheer);
	}

	private bool IsCheerFrame()
	{
		if (targetRenderer == null)
			return false;

		targetRenderer.GetPropertyBlock(block, 0);
		Texture tex = block.GetTexture(BaseMapId);
		if (tex == null)
			return false;

		string n = tex.name;
		return n.EndsWith("5") || n.EndsWith("6") || n.EndsWith("7");
	}

	private void OnDisable()
	{
		Shader.SetGlobalFloat(CheerId, 0f);
	}
}
