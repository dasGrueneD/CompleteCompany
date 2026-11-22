// 0.32: Die Gruppe-7-Fixes (LethalFixes, EnemySoundFixes, Matty's Fixes) greifen wie im Original direkt auf private Felder des Spiels zu.
// Dafür wird gegen eine "publizierte" Assembly-CSharp gebaut (tools/Publicizer, RefDir = refs3; publiziert: Assembly-CSharp und Unity.Netcode.Runtime) und Mono erlaubt den Zugriff
// zur Laufzeit über dieses Attribut (so machen es die Original-Mods auch).
[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("Assembly-CSharp")]
[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("Unity.Netcode.Runtime")]

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class IgnoresAccessChecksToAttribute : Attribute
    {
        public IgnoresAccessChecksToAttribute(string assemblyName) { }
    }
}
