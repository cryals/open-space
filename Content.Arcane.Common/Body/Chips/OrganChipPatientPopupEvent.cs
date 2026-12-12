using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Arcane.Common.Body.Chips;

/// <summary>
/// Tells only the patient about a chip operation; the client resolves text and identity.
/// </summary>
[Serializable, NetSerializable]
public sealed class OrganChipPatientPopupEvent(NetEntity user, bool removing) : EntityEventArgs
{
    public readonly NetEntity User = user;
    public readonly bool Removing = removing;
}
