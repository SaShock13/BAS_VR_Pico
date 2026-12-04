using UnityEngine;
using Zenject;

// Opt-in for an authored prototype already placed in the constructor, not menu previews.
public sealed class SceneAssemblyPart : MonoBehaviour
{
    [SerializeField] private PartConfig config;
    private Clean_AssemblySystem _assembly;
    [Inject] public void Construct(Clean_AssemblySystem assembly) => _assembly = assembly;
    private void Start()
    {
        if (_assembly != null && GetComponent<DronePartView>() == null)
            _assembly.RegisterScenePrototype(gameObject, config);
    }
}
