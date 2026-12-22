using UnityEngine;

namespace DroneVR
{
    /// <summary>Follows the virtual drone from behind and above, without tilting with it.</summary>
    public class ChaseCamera : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField] Vector3 offset = new Vector3(0f, 0.35f, -0.9f);

        public void Assign(Transform drone) => target = drone;

        void LateUpdate()
        {
            Quaternion heading = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
            transform.position = target.position + heading * offset;
            transform.LookAt(target.position + Vector3.up * 0.05f);
        }
    }
}
