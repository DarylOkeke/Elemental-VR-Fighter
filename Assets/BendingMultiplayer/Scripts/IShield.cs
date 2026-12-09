/// <summary>
/// Marker for anything that is a shield/wall. Lets the orb magnets and ultimate target-assist skip
/// shields with ONE check instead of a hard-coded list of shield classes (and it covers the replicated
/// shield proxies of the opponent, which are not any of the four shield classes).
/// </summary>
public interface IShield { }
