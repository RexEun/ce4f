using UnityEngine;

namespace GahyeonCon.Interactables
{
    public interface IShootable
    {
        void OnShot(Vector3 hitPoint, Vector3 hitNormal);
    }
}
