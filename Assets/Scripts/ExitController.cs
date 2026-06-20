// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using UnityEngine;
public class ExitController : MonoBehaviour
{
    public Material materialApagado;
    public Material materialEncendido;
    private MeshRenderer renderizador;

    void Start()
    {
        renderizador = GetComponent<MeshRenderer>();
        // Empieza apagada
        renderizador.material = materialApagado;
    }

    public void Desbloquear()
    {
        // Se llama desde el Player cuando recoge la llave
        renderizador.material = materialEncendido;
    }
}