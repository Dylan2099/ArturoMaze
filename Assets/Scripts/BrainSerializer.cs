// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using UnityEngine;
// Capa de serializacion dependiente de Unity (JsonUtility).
// Se mantiene separada de Brain para que Brain sea C# puro y pueda
// entrenarse/testearse fuera del editor.
public static class BrainSerializer
{
    public static string ToJson(Brain brain)
    {
        return JsonUtility.ToJson(brain.ToData());
    }

    public static Brain FromJson(string json)
    {
        BrainData data = JsonUtility.FromJson<BrainData>(json);
        return Brain.FromData(data);
    }
}
