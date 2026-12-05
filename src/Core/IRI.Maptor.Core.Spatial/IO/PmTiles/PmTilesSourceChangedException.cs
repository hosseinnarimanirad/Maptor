using System;

namespace IRI.Maptor.Core.Spatial.IO.PmTiles;

/// <summary>
/// The archive behind a reader was replaced while it was being read (a server answered a range request for a
/// file that is no longer the one first read). A reader opened again on the same address reads the new file.
/// </summary>
public sealed class PmTilesSourceChangedException : Exception
{
    public PmTilesSourceChangedException(string message) : base(message) { }
}
