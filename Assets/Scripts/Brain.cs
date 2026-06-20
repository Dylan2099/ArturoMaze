// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;

// Estructura auxiliar para poder guardar el cerebro en JSON.
// Mantiene el formato exacto de versiones anteriores para compatibilidad
// con cerebros ya guardados en disco / PlayerPrefs.
[Serializable]
public class BrainData
{
    public int numInputs;
    public int numHidden;
    public int numOutputs;
    public float[] flattenedInputHidden;
    public float[] flattenedHiddenOutput;
    public float[] flattenedBiasHidden;
    public float[] flattenedBiasOutput;
    public int lineageId;
    public int parentLineageId;
}

// C# PURO: sin dependencias de UnityEngine.
// Esto permite entrenar y testear la red fuera del editor (consola, CI, NUnit)
// y garantiza determinismo total cuando se inyecta un System.Random con semilla.
// La serializacion JSON (que depende de Unity) vive en BrainSerializer.
public class Brain
{
    // 8 raycast + 2 brujula + 1 visitas_celda_actual + 1 flag_tiene_llave
    // + 4 visitas_celdas_vecinas (N/S/O/E).
    // Las 4 ultimas entradas dan a la red la informacion minima para aprender
    // una estrategia tipo Tremaux ("prefiere la celda menos visitada"), que es
    // la que permite resolver laberintos arbitrarios sin memoria interna.
    public int numInputs = 16;
    public int numHidden = 24;
    public int numOutputs = 4;

    public float[,] weightsInputHidden;
    public float[,] weightsHiddenOutput;

    // Bias: permite a cada neurona tener un nivel de activacion base
    // independiente de las entradas. Sin bias, si todos los inputs son 0,
    // todas las neuronas producen exactamente 0 y la red queda paralizada.
    public float[] biasHidden;
    public float[] biasOutput;

    // Trazabilidad filogenética.
    // lineageId: identidad única de este individuo.
    // parentLineageId: linaje del padre inmediato (-1 = raíz aleatoria).
    // Clone() copia ambos IDs (mismo individuo).
    // Mutate() renueva lineageId antes de alterar pesos (crea un hijo nuevo).
    public int lineageId;
    public int parentLineageId = -1;
    static int nextLineageId = 1;

    // RNG por defecto cuando el llamador no inyecta uno (modo no-determinista).
    static readonly Random fallbackRng = new Random();

    public Brain(Random rng = null)
    {
        weightsInputHidden = new float[numInputs, numHidden];
        weightsHiddenOutput = new float[numHidden, numOutputs];
        biasHidden = new float[numHidden];
        biasOutput = new float[numOutputs];
        lineageId = nextLineageId++;
        parentLineageId = -1;
        RandomInitBrain(rng ?? fallbackRng);
    }

    // Constructor sin inicializacion aleatoria (para Clone y deserializacion).
    Brain(bool skipInit)
    {
        weightsInputHidden = new float[numInputs, numHidden];
        weightsHiddenOutput = new float[numHidden, numOutputs];
        biasHidden = new float[numHidden];
        biasOutput = new float[numOutputs];
        lineageId = nextLineageId++;
        parentLineageId = -1;
    }

    public void RandomInitBrain(Random rng)
    {
        for (int i = 0; i < numInputs; i++)
            for (int j = 0; j < numHidden; j++)
                weightsInputHidden[i, j] = RandRange(rng, -1f, 1f);

        for (int i = 0; i < numHidden; i++)
            for (int j = 0; j < numOutputs; j++)
                weightsHiddenOutput[i, j] = RandRange(rng, -1f, 1f);

        for (int j = 0; j < numHidden; j++)
            biasHidden[j] = RandRange(rng, -1f, 1f);

        for (int j = 0; j < numOutputs; j++)
            biasOutput[j] = RandRange(rng, -1f, 1f);
    }

    public float[] Think(float[] inputs)
    {
        float[] hidden = new float[numHidden];
        float[] outputs = new float[numOutputs];

        for (int j = 0; j < numHidden; j++)
        {
            float sum = 0f;
            for (int i = 0; i < numInputs; i++)
                sum += inputs[i] * weightsInputHidden[i, j];

            // El bias desplaza la funcion de activacion, dando mas capacidad expresiva
            hidden[j] = (float)Math.Tanh(sum + biasHidden[j]);
        }

        for (int j = 0; j < numOutputs; j++)
        {
            float sum = 0f;
            for (int i = 0; i < numHidden; i++)
                sum += hidden[i] * weightsHiddenOutput[i, j];

            outputs[j] = (float)Math.Tanh(sum + biasOutput[j]);
        }

        return outputs;
    }

    public Brain Clone()
    {
        Brain clone = new Brain(skipInit: true);

        // Respetar las dimensiones de ESTE cerebro (pueden diferir de las
        // por defecto si se cargo un cerebro antiguo desde JSON).
        clone.numInputs = numInputs;
        clone.numHidden = numHidden;
        clone.numOutputs = numOutputs;
        clone.weightsInputHidden = new float[numInputs, numHidden];
        clone.weightsHiddenOutput = new float[numHidden, numOutputs];
        clone.biasHidden = new float[numHidden];
        clone.biasOutput = new float[numOutputs];

        Array.Copy(weightsInputHidden, clone.weightsInputHidden, weightsInputHidden.Length);
        Array.Copy(weightsHiddenOutput, clone.weightsHiddenOutput, weightsHiddenOutput.Length);
        Array.Copy(biasHidden, clone.biasHidden, biasHidden.Length);
        Array.Copy(biasOutput, clone.biasOutput, biasOutput.Length);

        // Clone es el mismo individuo: conserva identidad filogenética
        clone.lineageId = lineageId;
        clone.parentLineageId = parentLineageId;

        return clone;
    }

    // Mutacion con ruido Gaussiano (Box-Muller).
    // A diferencia de uniforme [-x, x], la Gaussiana concentra los cambios
    // cerca de 0 (refinamiento fino) con colas que permiten saltos ocasionales.
    // stdDev controla la magnitud: 0.1 = mutacion fina, 0.5 = exploracion agresiva.
    // IMPORTANTE: Mutate() convierte este cerebro en un HIJO genético del original.
    public void Mutate(float probability, float stdDev = 0.1f, Random rng = null)
    {
        rng = rng ?? fallbackRng;

        parentLineageId = lineageId;
        lineageId = nextLineageId++;

        for (int i = 0; i < numInputs; i++)
            for (int j = 0; j < numHidden; j++)
                if (rng.NextDouble() < probability)
                    weightsInputHidden[i, j] += GaussianNoise(rng, stdDev);

        for (int i = 0; i < numHidden; i++)
            for (int j = 0; j < numOutputs; j++)
                if (rng.NextDouble() < probability)
                    weightsHiddenOutput[i, j] += GaussianNoise(rng, stdDev);

        for (int j = 0; j < numHidden; j++)
            if (rng.NextDouble() < probability)
                biasHidden[j] += GaussianNoise(rng, stdDev);

        for (int j = 0; j < numOutputs; j++)
            if (rng.NextDouble() < probability)
                biasOutput[j] += GaussianNoise(rng, stdDev);
    }

    static float RandRange(Random rng, float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    // Aproximacion de distribucion normal via transformacion Box-Muller.
    // Garantiza que u1 y u2 sean > 0 para evitar log(0).
    static float GaussianNoise(Random rng, float stdDev)
    {
        double u1 = Math.Max(1e-9, rng.NextDouble());
        double u2 = Math.Max(1e-9, rng.NextDouble());
        double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return (float)(z * stdDev);
    }

    // ── Conversion a/desde la estructura serializable (sin Unity) ──

    public BrainData ToData()
    {
        BrainData data = new BrainData
        {
            numInputs = numInputs,
            numHidden = numHidden,
            numOutputs = numOutputs,
            lineageId = lineageId,
            parentLineageId = parentLineageId,
            flattenedInputHidden = new float[numInputs * numHidden],
            flattenedHiddenOutput = new float[numHidden * numOutputs],
            flattenedBiasHidden = new float[numHidden],
            flattenedBiasOutput = new float[numOutputs]
        };

        int idx = 0;
        for (int i = 0; i < numInputs; i++)
            for (int j = 0; j < numHidden; j++)
                data.flattenedInputHidden[idx++] = weightsInputHidden[i, j];

        idx = 0;
        for (int i = 0; i < numHidden; i++)
            for (int j = 0; j < numOutputs; j++)
                data.flattenedHiddenOutput[idx++] = weightsHiddenOutput[i, j];

        for (int j = 0; j < numHidden; j++)
            data.flattenedBiasHidden[j] = biasHidden[j];

        for (int j = 0; j < numOutputs; j++)
            data.flattenedBiasOutput[j] = biasOutput[j];

        return data;
    }

    public static Brain FromData(BrainData data)
    {
        Brain b = new Brain(skipInit: true);
        b.numInputs = data.numInputs;
        b.numHidden = data.numHidden;
        b.numOutputs = data.numOutputs;

        b.weightsInputHidden = new float[b.numInputs, b.numHidden];
        int idx = 0;
        for (int i = 0; i < b.numInputs; i++)
            for (int j = 0; j < b.numHidden; j++)
                b.weightsInputHidden[i, j] = data.flattenedInputHidden[idx++];

        b.weightsHiddenOutput = new float[b.numHidden, b.numOutputs];
        idx = 0;
        for (int i = 0; i < b.numHidden; i++)
            for (int j = 0; j < b.numOutputs; j++)
                b.weightsHiddenOutput[i, j] = data.flattenedHiddenOutput[idx++];

        b.biasHidden = new float[b.numHidden];
        if (data.flattenedBiasHidden != null && data.flattenedBiasHidden.Length == b.numHidden)
            for (int j = 0; j < b.numHidden; j++)
                b.biasHidden[j] = data.flattenedBiasHidden[j];

        b.biasOutput = new float[b.numOutputs];
        if (data.flattenedBiasOutput != null && data.flattenedBiasOutput.Length == b.numOutputs)
            for (int j = 0; j < b.numOutputs; j++)
                b.biasOutput[j] = data.flattenedBiasOutput[j];

        b.lineageId = data.lineageId > 0 ? data.lineageId : nextLineageId++;
        b.parentLineageId = data.parentLineageId;
        return b;
    }
}
