using System.Runtime.CompilerServices;

// Lets PlayMode tests call per-frame update methods directly (e.g. to assert they don't allocate).
[assembly: InternalsVisibleTo("DuneDrift.Tests.PlayMode")]
