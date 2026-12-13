using System.Reflection;
using GHPC;
using GHPC.Camera;
using GHPC.Crew;
using GHPC.Equipment.Optics;
using GHPC.Player;
using GHPC.Utility;
using GHPC.Vehicle;
using GHPC.Weapons;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace M1A1Abrams
{
    internal class CamSlotIsCITV : MonoBehaviour
    {
        void Awake()
        {
            enabled = false;
        }
    }

    [HarmonyPatch(typeof(CrewManager), "DisableGunner")]
    public class CITVOverrideGunnerDeath
    {
        public static bool Prefix(CrewManager __instance)
        {
            if (!__instance.Unit.transform.GetComponentInChildren<CITV>(true)) return true;
          
            __instance.DisableCrewMemberBase(CrewPosition.Gunner);

            if (__instance.GetCrewBrain(CrewPosition.Commander).Incapacitated)
            {
                return true;
            }

            __instance.GetCrewBrain(CrewPosition.Gunner).Suspended = false;

            return false;
        }
    }

    [HarmonyPatch(typeof(CrewManager), "DisableCommander")]
    public class CITVOverrideCommanderDeath
    {
        public static bool Prefix(CrewManager __instance)
        {
            if (!__instance.Unit.transform.GetComponentInChildren<CITV>(true)) return true;

            if (__instance.GetCrewBrain(CrewPosition.Gunner).Incapacitated)
            {
                __instance.Unit.NotifyCannotShoot();
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(CrewManager), "IsCrewMemberConscious")]
    public class CITVOverrideConscious
    {
        public static bool Prefix(CrewManager __instance, CrewPosition position, ref bool __result)
        {
            if (!__instance.Unit.transform.GetComponentInChildren<CITV>(true)) return true;
            if (position != CrewPosition.Gunner) return true;

            if (__instance.GetCrewBrain(CrewPosition.Gunner).Incapacitated)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    public class CITVManager : MonoBehaviour 
    {
        public GameObject monitor;
        public GameObject wfov;
        public GameObject nfov;
        private Transform canvas;
        private Transform _3d_reticle;
        private FieldInfo snapp;
        private FieldInfo max_distance; 

        private Vector3 CITVCurrentAimPoint
        {
            get
            {
                var cam_follow = CameraManager.Instance.CameraFollow;
                float _max_distance = (float)max_distance.GetValue(cam_follow.BufferedCamera);

                Ray ray = new Ray(cam_follow.BufferedCamera.transform.position, cam_follow.CurrentAimVector);
                RaycastHit raycastHit;

                if (!Physics.Raycast(ray, out raycastHit, _max_distance, ConstantsAndInfoManager.Instance.LaserRangefinderLayerMask.value))
                {
                    return cam_follow.BufferedCamera.transform.position + ray.direction * _max_distance;
                }

                return raycastHit.point;
            }
        }

        public static void Init() 
        {
            if (GameObject.Find("CITV manager") != null) return;

            GameObject manager_obj = new GameObject("CITV manager");
            manager_obj.transform.SetParent(GameObject.Find("_APP_GHPC_").transform);
            CITVManager manager = manager_obj.AddComponent<CITVManager>();           
        }

        void Awake() 
        {
            canvas = GameObject.Find("_APP_GHPC_").transform.Find("UIHUDCanvas");
            _3d_reticle = canvas.Find("3P aim reticle");

            monitor = GameObject.Instantiate(Assets.citv_monitor, GameObject.Find("_APP_GHPC_").transform);
            monitor.transform.localPosition = new Vector3(0f, 0f, 0f);
            monitor.transform.localEulerAngles = new Vector3(0f, 0f, 0f);
            monitor.GetComponent<Canvas>().sortingOrder = -1;
            monitor.SetActive(false);

            nfov = monitor.transform.Find("nfov").gameObject;
            wfov = monitor.transform.Find("wfov").gameObject;

            snapp = typeof(GHPC.Camera.BufferedCameraFollow).GetField("SNAPPINESS", BindingFlags.Static | BindingFlags.NonPublic);
            max_distance = typeof(GHPC.Camera.BufferedCameraFollow).GetField("MAX_AIM_DISTANCE", BindingFlags.Static | BindingFlags.NonPublic);
        }

        void Update() 
        {
            CameraSlot cam_slot = CameraManager.Instance._currentCamSlot;

            if (cam_slot != null && cam_slot.GetComponent<CamSlotIsCITV>() != null)
            {
                monitor.SetActive(true);
                _3d_reticle.gameObject.SetActive(false);

                nfov.gameObject.SetActive(cam_slot.CurrentFov < 10f);
                wfov.gameObject.SetActive(cam_slot.CurrentFov >= 10f);

                if (M1A1.citv_smooth.Value) 
                {
                    snapp.SetValue(null, 0.20f);
                }

                if (InputUtil.MainPlayer.GetButton("Smooth Aim")) 
                {
                    FireControlSystem fcs = PlayerInput.Instance.CurrentPlayerWeapon.Weapon.FCS;
                    fcs.SetAimWorldPosition(this.CITVCurrentAimPoint);
                }
            }
            else 
            {
                monitor.SetActive(false);
                _3d_reticle.gameObject.SetActive(true);

                if (M1A1.citv_smooth.Value)
                {
                    snapp.SetValue(null, 10f);
                }
            }
        }
    } 

    public class CITV : MonoBehaviour
    {
        public GameObject Model;

        private CameraSlot head_cam_slot;
        private CameraSlot citv_cam_slot;
        private CameraSlot nvg_cam_slot;
        private int citv_id;
        private int self_id;
        private float curr_sens = 5f;

        void OnUnitChanged(Unit unit)
        {
            enabled = unit.GetInstanceID() == self_id;

            if (!enabled)
            {
                var cam = GHPC.Camera.BufferedCameraFollow.Instance;
                Model.SetActive(true);
                cam.aimSensitivity3P = 5f;
            }
        }

        void Start()
        {
            Vehicle self = transform.GetComponent<Vehicle>();
            self_id = self.GetInstanceID();

            PlayerInput.Instance.PlayerUnitChangedByUnit += OnUnitChanged;

            head_cam_slot = self.DesignatedCameraSlots[0];
            nvg_cam_slot = head_cam_slot.LinkedNightSight;
            Transform commander_head = nvg_cam_slot.transform.parent;

            GameObject citv = GameObject.Instantiate(nvg_cam_slot.gameObject, commander_head);

            citv.AddComponent<CamSlotIsCITV>();

            citv_cam_slot = citv.GetComponent<CameraSlot>();
            citv_id = citv.GetInstanceID();

            citv_cam_slot.transform.localPosition = new Vector3(-1.1638f, -0.3435f, 1.2273f);
            citv_cam_slot.IsLinkedNightSight = true;
            citv_cam_slot.VisionType = NightVisionType.Thermal;
            citv_cam_slot.IsExterior = false;
            citv_cam_slot.BaseBlur = 0f;
            citv_cam_slot.OverrideFLIRResolution = true;
            citv_cam_slot.CanToggleFlirPolarity = true;
            citv_cam_slot.FLIRWidth = 1024;
            citv_cam_slot.FLIRHeight = 576;
            citv_cam_slot.DefaultFov = 15f;
            citv_cam_slot.OtherFovs = new float[] { 10f, 4f };
            citv_cam_slot.SpriteType = CameraSpriteManager.SpriteType.DefaultScope;
            citv_cam_slot.FLIRBlitMaterialOverride = Assets.flir_blit_mat_green_no_scan;

            SimpleNightVision citv_snv = citv.GetComponent<SimpleNightVision>();
            Component.Destroy(citv.GetComponent<PostProcessVolume>());

            GameObject post = GameObject.Instantiate(Assets.flir_post, citv.transform);
            post.transform.Find("MainCam Volume").gameObject.SetActive(false);

            PostProcessVolume post_vol = post.transform.Find("FLIR Only Volume").GetComponent<PostProcessVolume>();
            post_vol.enabled = true;
            citv_snv._postVolume = post_vol.GetComponent<PostProcessVolume>();
            citv_snv._postVolume.enabled = false;

            head_cam_slot.LinkedNightSight = citv_cam_slot;

            citv.SetActive(true);
        }

        void Update() 
        {
            var cam = GHPC.Camera.BufferedCameraFollow.Instance;

            if (
                self_id == PlayerInput.Instance.CurrentPlayerUnit.GetInstanceID() 
                && InputUtil.MainPlayer.GetButtonTimedPressDown("Toggle Night Sight", 0.5f)
                && cam.commanderHead != null && CameraSlot.ActiveInstance.AllowFreeLook
            ) {
                bool using_citv = head_cam_slot.LinkedNightSight.GetComponent<CamSlotIsCITV>() != null;
                CameraSlot new_slot = using_citv ? nvg_cam_slot : citv_cam_slot;

                head_cam_slot.LinkedNightSight = new_slot;
                CameraManager.Instance.AttachCamToSlot(new_slot);
            }

            if (cam.commanderHead == null || cam.commanderHead.gameObject.GetInstanceID() != citv_id)
            {
                Model.SetActive(true);
                cam.aimSensitivity3P = 5f;
                return;
            }

            curr_sens = 1.25f * (citv_cam_slot.CurrentFov / 60f);
            cam.aimSensitivity3P = curr_sens;
            Model.SetActive(false);
        }
    }
}
