namespace URGuru.Integrations.ObjectStorage;

public sealed class StorageObjectAlreadyExistsException : IOException
{
    public StorageObjectAlreadyExistsException() : base("Private storage object already exists.") { }
}
