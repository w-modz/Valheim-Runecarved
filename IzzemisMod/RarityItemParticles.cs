using UnityEngine;

namespace Runecarved
{
    internal static class RarityItemParticles
    {
        private const string ParticleObjectName = "RunecarvedRarityParticles";
        private const float EmissionRate = 10f;
        private const int MaxParticles = 30;

        public static void Apply(ItemDrop itemDrop, Color? color, float particleMultiplier = 1f)
        {
            if (color.HasValue)
            {
                Ensure(
                    itemDrop.transform,
                    color.Value,
                    Vector3.up * 0.15f,
                    0.1f,
                    particleMultiplier: particleMultiplier);
            }
            else
            {
                Remove(itemDrop.transform);
            }
        }

        public static ParticleSystem Ensure(
            Transform parent,
            Color color,
            Vector3 localPosition,
            float radius,
            string objectName = ParticleObjectName,
            Vector3? shapeScale = null,
            float particleMultiplier = 1f)
        {
            Transform existing = parent.Find(objectName);
            ParticleSystem system = existing != null ? existing.GetComponent<ParticleSystem>() : null;
            if (system == null)
            {
                system = CreateSystem(parent, objectName);
                if (system == null)
                {
                    return null;
                }
            }

            system.transform.localPosition = localPosition;
            ParticleSystem.MainModule main = system.main;
            main.maxParticles = Mathf.RoundToInt(MaxParticles * particleMultiplier);
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = EmissionRate * particleMultiplier;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.radius = radius;
            if (shapeScale.HasValue)
            {
                shape.scale = shapeScale.Value;
            }
            main.startColor = color;
            return system;
        }

        public static void Remove(Transform parent, string objectName = ParticleObjectName)
        {
            Transform existing = parent.Find(objectName);
            if (existing != null)
            {
                Object.Destroy(existing.gameObject);
            }
        }

        private static ParticleSystem CreateSystem(Transform parent, string objectName)
        {
            // Reuse the loot beam material so rarity effects do not allocate another particle material
            Material material = RuneLootBeam.GetSharedMaterial();
            if (material == null)
            {
                return null;
            }

            GameObject particleObject = new GameObject(objectName);
            particleObject.transform.SetParent(parent, false);

            ParticleSystem particles = particleObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 1f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.04f);
            main.maxParticles = MaxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = EmissionRate;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.75f, 0.2f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer renderer = particleObject.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            particles.Play();
            return particles;
        }
    }
}
