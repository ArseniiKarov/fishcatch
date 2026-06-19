using UnityEngine;

public class ToggleText : MonoBehaviour
{
    [SerializeField] public GameObject textMesh; // Ссылка на текстовый меш

    private void OnMouseDown()
    {
        // Включаем или выключаем текстовый меш
        textMesh.SetActive(!textMesh.activeSelf);
        Debug.Log("CLICK");
    }
}