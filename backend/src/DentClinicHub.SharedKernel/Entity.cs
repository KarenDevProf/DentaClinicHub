namespace DentClinicHub.SharedKernel;

/// <summary>Base type for entities identified by a Guid.</summary>
public abstract class Entity
{
    protected Entity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Entity id must not be empty.", nameof(id));
        }

        Id = id;
    }

    public Guid Id { get; }
}
