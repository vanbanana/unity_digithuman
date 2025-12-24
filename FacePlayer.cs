using UnityEngine;
using System.Collections; // ✅ 修复IEnumerator错误

public class FacePlayer : MonoBehaviour
{
    [Header("VR相机")]
    public Transform vrCamera;

    [Header("朝向设置")]
    public bool lockYAxis = true;
    public bool flipDirection = true;

    [Header("严格锁定模式")]
    public bool strictLock = true;
    public float rotationSpeed = 10f;
    public float updateInterval = 0.1f;

    [Header("位置锁定")]
    public bool lockPosition = false;
    public Vector3 relativePosition = new Vector3(0, 1.5f, 2f);

    void Start()
    {
        // ✅ 修复：不再使用XROrigin类型检查，直接找相机
        if (vrCamera == null)
        {
            // 方法1：找标签为MainCamera的相机（最可靠）
            var mainCam = GameObject.FindGameObjectWithTag("MainCamera");
            if (mainCam != null)
            {
                vrCamera = mainCam.transform;
                Debug.Log("[FacePlayer] 找到MainCamera");
            }
            else
            {
                // 方法2：找场景中所有相机，选择第一个
                var anyCamera = FindObjectOfType<Camera>();
                if (anyCamera != null)
                {
                    vrCamera = anyCamera.transform;
                    Debug.Log("[FacePlayer] 找到相机: " + anyCamera.name);
                }
            }
        }

        if (vrCamera != null)
        {
            Debug.Log($"[FacePlayer] 成功找到VR相机: {vrCamera.name}");
        }
        else
        {
            Debug.LogError("[FacePlayer] 未找到VR相机！请手动指定");
        }
    }

    void Update()
    {
        // 严格锁定模式
        if (strictLock && vrCamera != null)
        {
            FaceCamera();

            if (lockPosition)
            {
                transform.position = vrCamera.position + vrCamera.TransformDirection(relativePosition);
            }
        }
        // 非严格模式（协程）
        else if (!strictLock && vrCamera != null)
        {
            StartCoroutine(FaceCameraRoutine());
        }
    }

    IEnumerator FaceCameraRoutine()
    {
        while (true)
        {
            if (vrCamera != null)
            {
                FaceCamera();

                if (lockPosition)
                {
                    transform.position = vrCamera.position + vrCamera.TransformDirection(relativePosition);
                }
            }
            yield return new WaitForSeconds(updateInterval);
        }
    }

    void FaceCamera()
    {
        if (vrCamera == null) return;

        Vector3 direction = flipDirection ?
            transform.position - vrCamera.position :
            vrCamera.position - transform.position;

        if (lockYAxis)
        {
            direction.y = 0;
        }

        if (direction != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);

            if (strictLock)
            {
                transform.rotation = targetRotation;
            }
            else
            {
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    rotationSpeed * Time.deltaTime
                );
            }
        }
    }
}