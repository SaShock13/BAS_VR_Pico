using System;
using System.Collections.Generic;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class SparrowControllerModels : MonoBehaviour
{
    [Serializable]
    public sealed class Variant
    {
        public string id;
        public string title;
        public GameObject left;
        public GameObject right;
    }

    private const string Preference = "ControllerAppearance";
    private static SparrowControllerCatalog catalog;
    public static event Action Changed;
    public static event Action<Transform> ModelChanged;
    public static string Selected => PlayerPrefs.GetString(Preference, "standard");
    public static string Title => Current?.title ?? "Стандартные";
    private static Variant Current => catalog ? Array.Find(catalog.variants, option => option.id == Selected) : null;

    public static void Next()
    {
        if (!catalog || catalog.variants.Length == 0) return;
        int index = Array.FindIndex(catalog.variants, option => option.id == Selected);
        string next = index + 1 == catalog.variants.Length ? "standard" : catalog.variants[index + 1].id;
        PlayerPrefs.SetString(Preference, next);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        catalog = Resources.Load<SparrowControllerCatalog>("ControllerModels");
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (!catalog) return;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (var loader in root.GetComponentsInChildren<PXR_ControllerLoader>(true))
        {
            if (loader.GetComponent<SparrowControllerModels>()) continue;
            loader.gameObject.AddComponent<SparrowControllerModels>().loader = loader;
        }
    }

    private PXR_ControllerLoader loader;
    private Transform stock;
    private GameObject model;
    private GameObject currentPrefab;
    private Renderer[] hidden;
    private bool[] previous;

    private Animator stockAnimator;
    private AnimatorCullingMode previousCulling;
    private readonly List<BoneLink> links = new();
    private struct BoneLink
    {
        public Transform source, target;
        public Vector3 stockPosition, localPosition;
        public Quaternion stockRotation, localRotation;
    }

    private void OnDisable() => Restore();

    private void Restore()
    {
        bool changed = model || hidden != null;
        if (stockAnimator) stockAnimator.cullingMode = previousCulling;
        stockAnimator = null;
        if (hidden != null)
            for (int i = 0; i < hidden.Length; i++)
                if (hidden[i]) hidden[i].enabled = previous[i];
        if (model) { model.SetActive(false); Destroy(model); }
        model = null;
        hidden = null;
        stock = null;
        links.Clear();
        if (changed) ModelChanged?.Invoke(transform);
    }

    private void LateUpdate()
    {
        var option = Current;
        if (option == null)
        {
            if (model || hidden != null) Restore();
            return;
        }

        if (!stock || !model || (currentPrefab != option.left && currentPrefab != option.right))
        {
            Restore();
            foreach (Transform child in transform)
            {
                if (!child.gameObject.activeInHierarchy) continue;
                var animator = child.GetComponentInChildren<PXR_ControllerAnimator>();
                if (!animator || !child.name.StartsWith("PICO 4U ", StringComparison.Ordinal)) continue;
                bool right = animator.controller == PXR_Input.Controller.RightController;
                if (Bind(child, right ? loader.PICO_4U_R : loader.PICO_4U_L, right ? option.right : option.left, right)) break;
            }
        }
        if (!stock || !model) return;
        model.SetActive(stock.gameObject.activeInHierarchy);
        foreach (var link in links)
        {
            Vector3 offset = stock.InverseTransformPoint(link.source.position) - link.stockPosition;
            link.target.localPosition = link.localPosition + link.target.parent.InverseTransformVector(stock.TransformVector(offset));
            Quaternion delta = Quaternion.Inverse(stock.rotation) * link.source.rotation * Quaternion.Inverse(link.stockRotation);
            Quaternion parentInStock = Quaternion.Inverse(stock.rotation) * link.target.parent.rotation;
            Quaternion localDelta = Quaternion.Inverse(parentInStock) * delta * parentInStock;
            if (rightHand) localDelta = Reflect(localDelta, link.target.parent);
            link.target.localRotation = localDelta * link.localRotation;
        }


    }

    private bool rightHand;

    private Quaternion Reflect(Quaternion rotation, Transform parent)
    {
        Vector3 imaginary = new(rotation.x, rotation.y, rotation.z);
        Vector3 axis = parent.InverseTransformDirection(stock.right);
        imaginary = 2f * Vector3.Dot(imaginary, axis) * axis - imaginary;
        return new Quaternion(imaginary.x, imaginary.y, imaginary.z, rotation.w);
    }

    private bool Bind(Transform source, GameObject reference, GameObject prefab, bool right)
    {
        if (!reference || !prefab) return false;
        var sourceSkin = source.GetComponentInChildren<SkinnedMeshRenderer>();
        var restSkin = reference.GetComponentInChildren<SkinnedMeshRenderer>();
        if (!sourceSkin || !restSkin) return false;
        stock = source;
        stockAnimator = source.GetComponentInChildren<Animator>();
        if (stockAnimator) { previousCulling = stockAnimator.cullingMode; stockAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        rightHand = right;
        currentPrefab = prefab;
        hidden = source.GetComponentsInChildren<Renderer>(true);
        previous = new bool[hidden.Length];
        for (int i = 0; i < hidden.Length; i++)
        {
            previous[i] = hidden[i].enabled;
            hidden[i].enabled = false;
        }
        model = Instantiate(prefab, source, false);
        var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
        var targetAnimator = model.GetComponentInChildren<Animator>();
        if (targetAnimator) targetAnimator.enabled = false;


        foreach (Transform target in skin.bones)
        {
            string key = right ? target.name.Replace("SkinL", "SkinR") : target.name;
            if (key == "Skin") continue;
            Transform live = Array.Find(sourceSkin.bones, bone => bone.name == key);
            Transform rest = Array.Find(restSkin.bones, bone => bone.name == key);
            if (!live || !rest) continue;
            links.Add(new BoneLink {
                source = live, target = target,
                stockPosition = reference.transform.InverseTransformPoint(rest.position),
                stockRotation = Quaternion.Inverse(reference.transform.rotation) * rest.rotation,
                localPosition = target.localPosition, localRotation = target.localRotation
            });
        }
        ModelChanged?.Invoke(transform);
        return true;
    }
}


