using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(FishDeliveryZone))]
public sealed class FishingLevel : MonoBehaviour
{
    [System.Serializable]
    private struct Spot
    {
        public Vector2 bank;
        public Vector2 target;
        public float biteWindow;
    }

    [SerializeField] private XROrigin player;
    [SerializeField] private Terrain terrain;
    [SerializeField] private Transform water;
    [SerializeField] private Vector2 supplyRack;
    [SerializeField] private Spot[] spots;

    private FishDeliveryZone delivery;
    private FishSwim[] fish;
    private FishSwim hooked;
    private Vector3 hookedOrigin;
    private FishSwim landed;
    private FishingRod rod;
    private XRGrabInteractable bait;
    private Transform props;
    private Transform marker;
    private TextMesh guide;
    private GameObject markerPost;
    private Material propMaterial;
    private Material rodMaterial;
    private Material tackleMaterial;
    private GameObject crateModel;
    private Material lineMaterial;
    private Vector3 rack;
    private Vector3 fishRest;
    private float hintUntil;
    private string hint;
    private string displayedAction;
    private int displayedCount = -1;
    private Transform desktopGrip;
    private Transform desktopFishGrip;
    private bool carryingOnDesktop;

    private bool Desktop => desktopGrip != null;

    private Spot CurrentSpot => spots[Mathf.Min(delivery.DeliveredCount, spots.Length - 1)];
    private Vector3 Bank => AboveGround(CurrentSpot.bank);
    private Vector3 Target => new Vector3(CurrentSpot.target.x, water.position.y, CurrentSpot.target.y);
    private Vector3 PlayerPosition => player.Camera.transform.position;

    public float BiteWindow => CurrentSpot.biteWindow;
    public bool CanCast => landed == null && !delivery.IsComplete &&
        DistanceOnGround(PlayerPosition, Bank) <= 3f;

    private void Start()
    {
        delivery = GetComponent<FishDeliveryZone>();
        fish = FindObjectsByType<FishSwim>(FindObjectsSortMode.None);
        foreach (FishSwim swimmer in fish)
            swimmer.RequireRod();

        propMaterial = new Material(Shader.Find("Standard"));
        rodMaterial = MakeTackleMaterial("RodAlbedo", 0.26f);
        tackleMaterial = MakeTackleMaterial("TacklePalette", 0.16f);
        crateModel = LoadTackle<GameObject>("OpenCrate");
        lineMaterial = new Material(Shader.Find("Sprites/Default"));
        props = new GameObject("Fishing props").transform;
        props.SetParent(transform, false);
        rack = AboveGround(supplyRack);
        CreateTackle();
        CreateGuide();
        delivery.FishDelivered += OnFishDelivered;

        if (FishingDesktopControls.ShouldUseDesktop())
        {
            var controls = player.gameObject.AddComponent<FishingDesktopControls>();
            controls.Initialize(this, player);
            Transform camera = player.Camera.transform;
            desktopGrip = Child("Desktop rod grip", camera, new Vector3(0.35f, -0.39f, 0.39f));
            desktopGrip.localRotation = Quaternion.Euler(-12f, -9f, 0f);
            desktopFishGrip = Child("Desktop fish grip", camera, new Vector3(-0.31f, -0.37f, 0.56f));
            rod.SetDesktopGrip(null);
        }
    }

    private void OnDestroy()
    {
        if (delivery != null)
            delivery.FishDelivered -= OnFishDelivered;
        if (guide != null)
            Destroy(guide.gameObject);
        Destroy(propMaterial);
        Destroy(rodMaterial);
        Destroy(tackleMaterial);
        Destroy(lineMaterial);
    }

    private void Update()
    {
        UpdateBait();
        RecoverFish();
        UpdateGuide();
    }

    private void LateUpdate()
    {
        if (carryingOnDesktop && landed != null)
            landed.CarryAt(desktopFishGrip.position, desktopFishGrip.rotation);
    }

    public void InteractDesktop()
    {
        if (!Desktop || delivery.IsComplete)
            return;

        if (carryingOnDesktop)
        {
            if (DistanceOnGround(PlayerPosition, transform.position) <= 1.8f)
                delivery.Deliver(landed);
            return;
        }

        if (landed != null)
        {
            if (Vector3.Distance(PlayerPosition, landed.transform.position) <= 1.8f)
            {
                carryingOnDesktop = true;
                landed.CarryAt(desktopFishGrip.position, desktopFishGrip.rotation);
            }
            return;
        }

        if (rod.Held)
            rod.SetDesktopGrip(null);
        else if (Vector3.Distance(PlayerPosition, rod.transform.position) <= 1.8f)
            rod.SetDesktopGrip(desktopGrip);
    }

    public void FishDesktop() => rod.FishDesktop();
    public void SetDesktopReel(bool held) => rod.SetDesktopReel(held);
    public void ResetDesktopLine() => rod.ResetLine();

    public Vector3 AimAtWater(Vector3 from) => Vector3.ProjectOnPlane(Target - from, Vector3.up).normalized;

    public bool CanUseBaitShortcut =>
        bait.gameObject.activeSelf && !bait.isSelected && Vector3.Distance(PlayerPosition, bait.transform.position) < 1.8f;

    public void Hint(string message)
    {
        hint = message;
        hintUntil = Time.time + 2.75f;
    }

    public void ReturnRod()
    {
        Vector3 home = DistanceOnGround(rod.transform.position, Bank) < 8f ? Bank : rack;
        PlaceRod(home);
    }

    public bool TryLandCast(Vector3 start, Vector3 aim, float speed, out Vector3 end)
    {
        Vector3 towardTarget = Vector3.ProjectOnPlane(Target - start, Vector3.up);
        bool assisted = Vector3.Angle(aim, towardTarget) <= 24f;
        end = assisted ? Target : start + aim * Mathf.Clamp(4f + speed, 5f, 12f);
        float ground = GroundHeight(end);
        end.y = Mathf.Max(water.position.y, ground + 0.03f);
        return aim.sqrMagnitude > 0f && DistanceOnGround(end, Target) <= 5f &&
            ground < water.position.y - 0.12f;
    }

    public bool HookFish(Vector3 from)
    {
        FishSwim nearest = null;
        float bestDistance = float.PositiveInfinity;
        foreach (FishSwim swimmer in fish)
        {
            if (swimmer == null || swimmer.IsCaught)
                continue;

            float distance = (swimmer.transform.position - from).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = swimmer;
            }
        }

        if (nearest == null)
            return false;

        hooked = nearest;
        hookedOrigin = hooked.transform.position;
        return true;
    }

    public void ReelFish(Vector3 position)
    {
        if (hooked != null)
            hooked.FollowHook(position + Vector3.down * 0.18f);
    }

    public void ReleaseFish()
    {
        if (hooked == null)
            return;

        hooked.ReleaseHook(hookedOrigin);
        hooked = null;
    }

    public void LandFish()
    {
        if (hooked == null)
            return;

        landed = hooked;
        hooked = null;
        fishRest = Bank + new Vector3(-0.65f, 0f, 0.5f);
        fishRest.y = GroundHeight(fishRest) + 0.9f;
        landed.Land(fishRest);
    }

    private void RecoverFish()
    {
        if (landed == null || carryingOnDesktop || landed.IsHeld)
            return;

        Vector3 position = landed.transform.position;
        if (position.y < water.position.y - 0.15f || position.y < GroundHeight(position) - 0.3f)
            landed.Land(fishRest);
    }

    private void OnFishDelivered(FishSwim deliveredFish)
    {
        if (landed == deliveredFish)
        {
            landed = null;
            carryingOnDesktop = false;
        }

        Vector3 slot = transform.position + new Vector3(delivery.DeliveredCount == 1 ? -0.26f : 0.26f, 0.94f, 0f);
        deliveredFish.StoreAt(slot);
        hintUntil = 0f;
        if (!rod.Held && !delivery.IsComplete)
            PlaceRod(rack);
    }

    private void UpdateBait()
    {
        bool needsBait = rod.Current == FishingRod.Phase.Empty && landed == null && !delivery.IsComplete;
        if (needsBait != bait.gameObject.activeSelf)
            bait.gameObject.SetActive(needsBait);
        if (!needsBait)
            return;

        if (bait.isSelected)
        {
            if (rod.Held && Vector3.Distance(bait.transform.position, rod.HookPosition) < 0.19f)
            {
                rod.AttachBait();
                bait.gameObject.SetActive(false);
            }
            return;
        }

        Vector3 home = DistanceOnGround(PlayerPosition, Bank) < 5f ? Bank : rack;
        Vector3 homePosition = BaitPosition(home);
        if (bait.transform.position != homePosition)
            bait.transform.SetPositionAndRotation(homePosition, Quaternion.identity);
    }

    private void UpdateGuide()
    {
        string action;
        Vector3 destination;
        bool showMarker = true;

        if (delivery.IsComplete)
        {
            action = "Ужин готов. Торт ждёт у костра!";
            destination = transform.position;
        }
        else if (landed != null)
        {
            bool carrying = carryingOnDesktop || landed.IsHeld;
            action = Desktop
                ? (carrying ? "Подойди к ящику у костра и нажми E." : "Подойди к рыбе и нажми E.")
                : (carrying ? "Отнеси рыбу в зону у костра." : "Возьми пойманную рыбу.");
            destination = carrying ? transform.position : landed.transform.position;
        }
        else if (!rod.Held)
        {
            action = Desktop
                ? "Подойди к стойке и нажми E, чтобы взять удочку."
                : "Для ужина нужна рыба. Возьми удочку кнопкой захвата.";
            destination = rod.transform.position;
        }
        else if (Time.time < hintUntil &&
            (rod.Current == FishingRod.Phase.Ready || rod.Current == FishingRod.Phase.Empty))
        {
            action = hint;
            destination = rod.Current == FishingRod.Phase.Ready ? Target : bait.transform.position;
        }
        else if (rod.Current == FishingRod.Phase.Empty)
        {
            action = Desktop
                ? "Подойди к ящику и нажми F, чтобы насадить наживку."
                : "Другой рукой возьми наживку и поднеси к крючку.";
            destination = bait.transform.position;
        }
        else if (!CanCast && rod.Current == FishingRod.Phase.Ready)
        {
            action = delivery.DeliveredCount == 0 ? "Подойди к первой точке на берегу." : "Подойди ко второй точке на берегу.";
            destination = Bank;
        }
        else
        {
            destination = Target;
            showMarker = rod.Current == FishingRod.Phase.Ready;
            action = rod.Current switch
            {
                FishingRod.Phase.Ready => Desktop ? "F — забросить поплавок к метке." : "Направь удочку к кругу и махни вперёд.",
                FishingRod.Phase.Bite => Desktop ? "Клюёт! Нажми F для подсечки." : "Клюёт! Быстро подними удочку.",
                FishingRod.Phase.Reeling => Desktop ? "Удерживай ЛКМ, чтобы подтянуть рыбу." : "Удерживай курок, чтобы подтянуть рыбу.",
                _ => Desktop ? "Следи за поплавком. R сматывает леску." : "Следи за поплавком. Курок сматывает леску."
            };
        }

        if (Desktop && Cursor.lockState != CursorLockMode.Locked)
            action = "Щёлкни по окну игры. WASD — ходьба, мышь — обзор.";

        marker.gameObject.SetActive(showMarker);
        if (showMarker)
        {
            bool onWater = destination == Target;
            marker.position = destination + Vector3.up * (onWater ? 0.06f : 0.23f);
            float scale = onWater ? 1.4f : Mathf.Clamp(DistanceOnGround(PlayerPosition, destination) * 0.06f, 0.22f, 1.6f);
            marker.localScale = new Vector3(scale, 1f, scale);
            bool far = !onWater && DistanceOnGround(PlayerPosition, destination) > 4f;
            markerPost.SetActive(far);
            if (far)
                marker.position += Vector3.up * 0.65f;
        }

        if (displayedAction != action || displayedCount != delivery.DeliveredCount)
        {
            displayedAction = action;
            displayedCount = delivery.DeliveredCount;
            guide.text = $"Ужин в лагере  ·  Улов {displayedCount}/{delivery.Required}\n{action}";
        }
    }

    private void CreateTackle()
    {
        Transform root = Child("Fishing rod", props, Vector3.zero);
        AddModel(LoadTackle<GameObject>("SpinningRod"), root, Vector3.zero, Vector3.one, rodMaterial);
        Transform crank = AddModel(LoadTackle<GameObject>("ReelCrank"), root,
            new Vector3(-0.025f, -0.049f, 0.107f), Vector3.one, rodMaterial);
        var grip = root.gameObject.AddComponent<CapsuleCollider>();
        grip.direction = 2;
        grip.radius = 0.037f;
        grip.height = 0.25f;

        Transform tip = Child("Final line guide", root, new Vector3(0f, -0.009f, 1.522f));
        Transform hook = Child("Hook", root, new Vector3(0f, -0.18f, 0.35f));
        AddModel(LoadTackle<GameObject>("Hook"), hook, Vector3.zero, Vector3.one, tackleMaterial);
        GameObject lureModel = LoadTackle<GameObject>("SoftLure");
        Transform attachedBait = AddModel(lureModel, hook, new Vector3(0f, -0.027f, -0.009f),
            Vector3.one * 0.58f, tackleMaterial);

        Transform bobber = AddModel(LoadTackle<GameObject>("Float"), props,
            Vector3.zero, Vector3.one, rodMaterial);
        LineRenderer line = CreateLine(root.gameObject, 9, 0.005f, Color.white);
        XRGrabInteractable rodGrab = MakeGrabbable(root);
        rod = root.gameObject.AddComponent<FishingRod>();
        rod.Initialize(this, player.transform, rodGrab, tip, hook, attachedBait, bobber, line, crank);
        ReturnRod();

        Transform baitObject = Child("Bait", props, Vector3.zero);
        AddModel(lureModel, baitObject, Vector3.zero, Vector3.one, tackleMaterial);
        baitObject.gameObject.AddComponent<SphereCollider>().radius = 0.067f;
        bait = MakeGrabbable(baitObject);
        baitObject.position = BaitPosition(rack);

        GameObject bench = LoadTackle<GameObject>("Workbench");
        CreateRack("Camp tackle rack", rack, bench, true);
        foreach (Spot spot in spots)
            CreateRack("Bank tackle rack", AboveGround(spot.bank), bench, true);
        CreateRack("Catch tray", transform.position, bench, false);
    }

    private void CreateRack(string name, Vector3 floor, GameObject bench, bool baitRack)
    {
        Transform table = Child(name, props, Vector3.zero);
        table.position = floor;
        AddModel(bench, table, Vector3.zero, Vector3.one, tackleMaterial);
        var collider = table.gameObject.AddComponent<BoxCollider>();
        collider.center = Vector3.up * 0.39f;
        collider.size = new Vector3(1.4f, 0.78f, 0.8f);

        Vector3 position = baitRack ? new Vector3(0.25f, 0.78f, -0.25f) : Vector3.up * 0.78f;
        Vector3 size = baitRack ? new Vector3(0.30f, 0.20f, 0.25f) : new Vector3(0.76f, 0.20f, 0.55f);
        AddModel(crateModel, table, position, size, tackleMaterial);
    }

    private void PlaceRod(Vector3 home)
    {
        rod.transform.SetPositionAndRotation(home + new Vector3(-0.4f, 0.90f, 0.05f),
            Quaternion.Euler(0f, 90f, 0f));
    }

    private static Vector3 BaitPosition(Vector3 home) => home + new Vector3(0.25f, 0.91f, -0.25f);

    private Material MakeTackleMaterial(string texture, float gloss)
    {
        var material = new Material(propMaterial) { mainTexture = LoadTackle<Texture2D>(texture) };
        material.SetFloat("_Glossiness", gloss);
        return material;
    }

    private static T LoadTackle<T>(string name) where T : Object =>
        Resources.Load<T>("FishCatchTackle/" + name);

    private static Transform AddModel(GameObject model, Transform parent, Vector3 position,
        Vector3 scale, Material material)
    {
        Transform visual = Instantiate(model, parent, false).transform;
        visual.localPosition = position;
        visual.localScale = scale;
        foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>())
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        return visual;
    }

    private void CreateGuide()
    {
        Transform hud = Child("Fishing instructions", player.Camera.transform, new Vector3(0f, -0.30f, 1.55f));
        Primitive("Text backdrop", PrimitiveType.Cube, hud, new Vector3(0f, 0f, 0.025f),
            new Vector3(1.19f, 0.13f, 0.025f), new Color(0.025f, 0.04f, 0.037f));
        var textRenderer = hud.gameObject.AddComponent<MeshRenderer>();
        guide = hud.gameObject.AddComponent<TextMesh>();
        guide.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textRenderer.sharedMaterial = guide.font.material;
        textRenderer.shadowCastingMode = ShadowCastingMode.Off;
        textRenderer.receiveShadows = false;
        guide.anchor = TextAnchor.MiddleCenter;
        guide.alignment = TextAlignment.Center;
        guide.characterSize = 0.037f;
        guide.fontSize = 54;
        guide.color = Color.white;

        marker = Child("Objective marker", props, Vector3.zero);
        LineRenderer ring = CreateLine(marker.gameObject, 32, 0.038f, new Color(1f, 0.78f, 0.22f));
        ring.loop = true;
        markerPost = Primitive("Waypoint", PrimitiveType.Cube, marker, Vector3.up * 0.48f,
            new Vector3(0.12f, 0.9f, 0.12f), new Color(1f, 0.65f, 0.08f)).gameObject;
        ring.useWorldSpace = false;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = 2f * Mathf.PI * i / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
        }
    }

    private Transform Primitive(string name, PrimitiveType shape, Transform parent, Vector3 offset,
        Vector3 scale, Color color, bool hasCollider = false)
    {
        GameObject item = GameObject.CreatePrimitive(shape);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = offset;
        item.transform.localScale = scale;
        if (!hasCollider)
            item.GetComponent<Collider>().enabled = false;
        var renderer = item.GetComponent<Renderer>();
        renderer.sharedMaterial = propMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_Color", color);
        renderer.SetPropertyBlock(properties);
        return item.transform;
    }

    private LineRenderer CreateLine(GameObject owner, int vertices, float width, Color color)
    {
        var line = owner.AddComponent<LineRenderer>();
        line.sharedMaterial = lineMaterial;
        line.positionCount = vertices;
        line.startWidth = line.endWidth = width;
        line.startColor = line.endColor = color;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private static XRGrabInteractable MakeGrabbable(Transform item)
    {
        var body = item.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        var grab = item.gameObject.AddComponent<XRGrabInteractable>();
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.throwOnDetach = false;
        return grab;
    }

    private static Transform Child(string name, Transform parent, Vector3 position)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        child.localPosition = position;
        return child;
    }

    private Vector3 AboveGround(Vector2 location)
    {
        var position = new Vector3(location.x, 0f, location.y);
        position.y = GroundHeight(position);
        return position;
    }

    private float GroundHeight(Vector3 position) => terrain.SampleHeight(position) + terrain.transform.position.y;

    private static float DistanceOnGround(Vector3 a, Vector3 b) =>
        Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
}
