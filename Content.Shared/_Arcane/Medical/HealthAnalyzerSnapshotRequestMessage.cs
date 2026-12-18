using Robust.Shared.Serialization;

namespace Content.Shared.MedicalScanner;

[Serializable, NetSerializable]
public sealed class HealthAnalyzerSnapshotRequestMessage : BoundUserInterfaceMessage;
