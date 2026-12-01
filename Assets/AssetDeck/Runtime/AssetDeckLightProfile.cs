// AssetDeck — runtime component that keeps an IES profile's data on a light.
//
// This deliberately lives OUTSIDE the Editor folder. Anything with a MonoBehaviour
// in an Editor-only assembly cannot be saved into a scene: the scene keeps a
// reference to a component whose type does not exist in a player build, and Unity
// reports "referenced script (unknown) ... will be lost" — and breaks the build.
//
// Unity's rule, for reference:
//   * Scripts under any folder named "Editor" are compiled into an Editor-only
//     assembly and are stripped from builds.
//   * Components you attach to GameObjects must live in a normal (runtime)
//     assembly.
//
// This file has no UnityEditor dependency, so it compiles in both.

using UnityEngine;

namespace AssetDeck
{
    /// <summary>
    /// Carries the parsed values of an IES photometric profile on a light.
    /// Unity has no native IES support in Built-in, URP or HDRP, so rather than
    /// throwing the photometry away, the numbers stay on the GameObject where
    /// project tooling (or a future photometric shader) can use them.
    /// </summary>
    [DisallowMultipleComponent]
    public class AssetDeckLightProfile : MonoBehaviour
    {
        [Tooltip("The imported .ies file, as a text asset.")]
        public TextAsset Profile;

        [Tooltip("Total luminous flux from the profile's header.")]
        public double Lumens;

        [Tooltip("Lamp wattage, when the profile declares it.")]
        public double Watts;

        public string Manufacturer;
        public string Luminaire;
        public string Lumcat;

        [Tooltip("Provider the profile came from, e.g. \"ies\".")]
        public string Source;
    }
}
