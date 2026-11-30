using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;


public class FlashbackManager : Singleton<FlashbackManager>
{
 
    [SerializeField] private Material highlightShader;
    
    [Header("Transition")]
    [SerializeField] private FlashbackContext m_ctx;
    public BoolEventChannel enableFlashback;
    [SerializeField] private GameObject[] m_GoInFlashback;
    [SerializeField] private GameObject m_leaveFlashback;
    [SerializeField] private DynamicTextSetting displaySetting;
    [SerializeField] private ItemEventChannel itemEvent;
    [SerializeField] private NoteEvent note;
    private Interactable _flashbackObject;
    private List<Interactable> _spawnedObjects = new();
    private List<List<Item>> _flashbackItems = new() { new List<Item>() };
    private Item _currentItem;
    DynamicText flashbackClueDisplay;



    [SerializeField] private Check m_flashBackState;
    private AsyncFiniteStateMachine<FlashbackState> _stateMachine;

    protected override void Awake()
    {
        FsmSetup();
        base.Awake();
    }

    private void Start()
    {
        _ = _stateMachine.TransitionTo(FlashbackState.Inactive);
        m_leaveFlashback.transform.localPosition += new Vector3(0, UIManager.Instance.AspectRatioOffset(), 0);
        
    }
    
    private void SetCurrentItem(Item item) => _currentItem = item;

    private void OnEnable()
    {
        enableFlashback.OnEventRaised += OnFlashback;
        itemEvent.OnEventRaised += SetCurrentItem;
    }

    private void OnDisable()
    {
        enableFlashback.OnEventRaised -= OnFlashback;
        itemEvent.OnEventRaised -= SetCurrentItem;
    }

    private void OnDestroy()
    {
        ForceResetFlashbackState();
    }
    
    public bool InFlashbackState()
    {
        return m_ctx.flashbackState;
    }

    private async void OnFlashback(bool enable)
    {
        try
        {
            if (enable) await _stateMachine.TransitionTo(FlashbackState.Active);
            else await _stateMachine.TransitionTo(FlashbackState.Inactive);
        }
        catch (Exception e)
        {
           Debug.LogError(e);
        }
    }

    private void SpawnFlashObject()
    {
        if(!_currentItem) return;
        if (!_flashbackItems[0].Contains(_currentItem))
            _flashbackItems[0]?.Add(_currentItem);
        
        //if (_flashbackObject) return;

        foreach (var item in m_GoInFlashback)
        {
            item.SetActive(true);
        }

        foreach (var item in _flashbackItems[0])
        {
            var fb = item.flashbackInfo;
            NotebookManager.Instance.UpdateFlashbackInfo(item, fb.info);

            if (!fb.characterPrefab || !fb.key) return;

            var t = TransformKeyManager.Instance.GetTransform(fb.key);

            if (!t)
            {
                Debug.LogError("No transform key found or not transform instance create, check plis");
                return;
            }
            var position = t.position + fb.offset;
            var rotation = t.rotation;

            var flashbackObject = Instantiate(fb.characterPrefab, position, rotation);

            if (flashbackObject.TryGetComponent<TextComponent>(out var textComponent))
            {
                textComponent.Init(fb.info);
            }

            _spawnedObjects.Add(flashbackObject);
        }

    }


    private void Despawn()
    {
        Debug.Log("Despawn");

        foreach (var item in m_GoInFlashback)
        {
            item.SetActive(false);
        }

        if (_flashbackItems[0].Any(item => !item?.flashbackInfo!?.characterPrefab)) return;

        foreach (var item in _spawnedObjects)
        {
            Destroy(item?.gameObject);
        }
        
        _spawnedObjects = new();      
        _currentItem = null;

    }
    private void FsmSetup()
    {
        var inactive = new FlashbackInactiveState(m_ctx);
        var active = new FlashbackActiveState(
            m_ctx,
            SpawnFlashObject,
            Despawn
        );
        _stateMachine = new AsyncFiniteStateMachine<FlashbackState>
                .Builder()
            .State(FlashbackState.Inactive, inactive)
            .State(FlashbackState.Active, active)
            .Build(FlashbackState.Inactive);
    }
    
    private void ForceResetFlashbackState()
    {
       
        if (m_ctx != null && m_ctx.flashbackMaterial != null)
        {
            m_ctx.flashbackMaterial.SetFloat("_Control", 0f);
        }

        
        if (m_ctx != null && m_ctx.flashbackInputReader != null)
        {
            m_ctx.flashbackInputReader.SetEnable(false);
        }

        Despawn();
    }
 
}
[Serializable]
public class FlashbackContext
{
    [Header("Transition")]
    public UITransitionEffect transitionEffect;
    public FlashbackInputReader flashbackInputReader;
    
    [Header("Material")]
    public Material flashbackMaterial;
    [Range(0.5f,1f)]public float targetValue;
    public float lerpDuration;
    
    public BoolEventChannel enableFlashback;

    public bool flashbackState;

}


public enum FlashbackState
{
    Active,
    Inactive
}

public class FlashbackActiveState : IAsyncState  // Enter flashback 
{
    private readonly FlashbackContext _context;
    private readonly Action _spawn;
    private readonly Action _despawn;
    public FlashbackActiveState(FlashbackContext context,Action Spawn,Action Despawn)
    {
       _context = context;
       _spawn = Spawn;
       _despawn = Despawn;
    }

    public async Task OnEnter()
    {
        var fadeTask = _context.transitionEffect.FadeIn();
        var matTask =LerpMaterialFloat(
            _context.flashbackMaterial,
            "_Control",
            0f,
            _context.targetValue,
            _context.lerpDuration
        );
        await UniTask.WhenAll(fadeTask, matTask);
        _spawn?.Invoke();
        _context.flashbackState = true;
        _context.flashbackInputReader.SetEnable();
        _context.flashbackInputReader.ExitFlashback += Exit;
        await _context.transitionEffect.FadeOut();
     
    }

    private void Exit()
    {
        _context.enableFlashback.Raise(false);
    }

    public void Update()
    {
      
    }

    public async Task OnExit()
    {
       
        await _context.transitionEffect.FadeIn();
       
        _context.flashbackInputReader.ExitFlashback -= Exit;
        _context.flashbackInputReader.SetEnable(false);
    
        var fadeTask = _context.transitionEffect.FadeOut();
        var matTask =LerpMaterialFloat(
            _context.flashbackMaterial,
            "_Control",
            _context.targetValue,
            _context.targetValue / 2,
            _context.lerpDuration
        );
        
        await UniTask.WhenAll(matTask,fadeTask);
        _despawn?.Invoke();
        var fade2Task = _context.transitionEffect.FadeOut();
        var mat2Task =LerpMaterialFloat(
            _context.flashbackMaterial,
            "_Control",
            _context.targetValue / 2,0
            
            ,
            _context.lerpDuration
        );
        
        await UniTask.WhenAll(fade2Task,mat2Task);
        
     
    }
    
    
   private  async UniTask LerpMaterialFloat(
        Material mat,
        string property,
        float from,
        float to,
        float duration,
        CancellationToken token = default)
    {
        float time = 0;

        while (time < duration)
        {
            time += Time.deltaTime;
            float t = time / duration;
            float value = Mathf.Lerp(from, to, t);

            mat.SetFloat(property, value);

            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }

        mat.SetFloat(property, to);
    }
}

public class FlashbackInactiveState : IAsyncState // Back
{
    private readonly FlashbackContext _context;
    public FlashbackInactiveState(FlashbackContext context)
    {
        _context = context;
    }
    public Task OnEnter()
    {
        _context.flashbackState = false;
        return Task.CompletedTask;
    }
    

    public void Update()
    {
      
    }

    public Task OnExit()
    {
        return Task.CompletedTask;
    }
}

