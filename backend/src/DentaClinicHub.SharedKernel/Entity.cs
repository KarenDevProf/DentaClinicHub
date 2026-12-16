namespace DentaClinicHub.SharedKernel;

/// <summary>Base type for entities identified by a Guid (UUID v7 for new rows).</summary>
public abstract class Entity
{
    protected Entity()
        : this(Guid.CreateVersion7())
    {
    }

    protected Entity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Entity id must not be empty.", nameof(id));
        }

        Id = id;
    }

    public Guid Id { get; private set; }
}
