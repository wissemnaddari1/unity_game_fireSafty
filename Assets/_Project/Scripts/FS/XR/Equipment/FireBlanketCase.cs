using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>Wall case of the fire blanket: the flap opens once the blanket has been pulled out.</summary>
    public sealed class FireBlanketCase : MonoBehaviour
    {
        [SerializeField] FireBlanket blanket;
        [SerializeField] Transform flap;
        float _t;

        void Update()
        {
            if (flap == null || blanket == null) return;
            _t = Mathf.MoveTowards(_t, blanket.IsDeployed ? 1f : 0f, Time.deltaTime * 3f);
            flap.localRotation = Quaternion.Euler(-75f * _t, 0f, 0f);
        }
    }
}
