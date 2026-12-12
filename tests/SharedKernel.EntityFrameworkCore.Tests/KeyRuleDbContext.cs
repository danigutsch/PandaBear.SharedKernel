using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A PostgreSQL context whose keys carry a rule in every mapping that EF Core offers for a key.</summary>
/// <param name="options">The options.</param>
internal sealed class KeyRuleDbContext(DbContextOptions<KeyRuleDbContext> options) : DbContext(options)
{
    /// <summary>The rule of the order key.</summary>
    internal const string OrderRule = "order.id";

    /// <summary>The rule of the unique order reference.</summary>
    internal const string ReferenceRule = "order.reference";

    /// <summary>The rule of the composite key of the owned order lines.</summary>
    internal const string LineRule = "order.line";

    /// <summary>The rule of the archived order key.</summary>
    internal const string ArchivedOrderRule = "archived_order.id";

    /// <summary>The rule of the contract key.</summary>
    internal const string ContractRule = "contract.id";

    /// <summary>The rule of the payment key.</summary>
    internal const string PaymentRule = "payment.id";

    /// <summary>The rule of the party key.</summary>
    internal const string PartyRule = "party.id";

    /// <summary>The rule of the asset key.</summary>
    internal const string AssetRule = "asset.id";

    /// <summary>The rule of the alternate key of a ticket.</summary>
    internal const string TicketNumberRule = "ticket.number";

    /// <summary>Creates a context over a PostgreSQL data source.</summary>
    /// <param name="dataSource">The data source.</param>
    /// <returns>The context.</returns>
    internal static KeyRuleDbContext Create(NpgsqlDataSource dataSource) =>
        new(new DbContextOptionsBuilder<KeyRuleDbContext>().UseNpgsql(dataSource).Options);

    /// <summary>Creates a row of one mapping; two rows with the same ID violate the key under test.</summary>
    /// <param name="mapping">The mapping.</param>
    /// <param name="id">The repeated ID.</param>
    /// <returns>The row.</returns>
    internal static object CreateRow(KeyRuleCase mapping, Guid id) => mapping switch
    {
        KeyRuleCase.OwnTable => new Order { Id = id },
        KeyRuleCase.SameTableNameInAnotherSchema => new ArchivedOrder { Id = id },
        KeyRuleCase.SameTableNameWithoutRule => new DraftOrder { Id = id },
        KeyRuleCase.SplitTable => new Contract { Id = id, Terms = new ContractTerms { Id = id } },
        KeyRuleCase.DerivedTypeInBaseTable => new CardPayment { Id = id },
        KeyRuleCase.TablePerType => new Company { Id = id },
        KeyRuleCase.TablePerConcreteType => new Vehicle { Id = id },
        _ => new Ticket { Number = id },
    };

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DraftOrder>(draft =>
        {
            draft.ToTable("orders");
            draft.HasKey(entity => entity.Id);
        });
        modelBuilder.Entity<ArchivedOrder>(archived =>
        {
            archived.ToTable("orders", "archive");
            archived.HasKey(entity => entity.Id).HasUniqueRule(ArchivedOrderRule);
        });
        modelBuilder.Entity<Order>(order =>
        {
            order.ToTable("orders", "sales");
            order.HasKey(entity => entity.Id).HasUniqueRule(OrderRule);
            order.Property(entity => entity.Id).ValueGeneratedNever();
            order.HasIndex(entity => entity.Reference).HasUniqueRule(ReferenceRule);
            order.OwnsMany(entity => entity.Lines, line =>
            {
                line.ToTable("order_lines", "sales");
                line.WithOwner().HasForeignKey("OrderId");
                line.Property(entity => entity.Number).ValueGeneratedNever();
                line.HasKey("OrderId", nameof(OrderLine.Number)).HasUniqueRule(LineRule);
            });
        });
        modelBuilder.Entity<Contract>(contract =>
        {
            contract.ToTable("contracts");
            contract.HasKey(entity => entity.Id);
            contract.HasOne(entity => entity.Terms).WithOne().HasForeignKey<ContractTerms>(terms => terms.Id);
        });
        modelBuilder.Entity<ContractTerms>(terms =>
        {
            terms.ToTable("contracts");
            terms.HasKey(entity => entity.Id).HasUniqueRule(ContractRule);
        });
        modelBuilder.Entity<Payment>().HasKey(entity => entity.Id).HasUniqueRule(PaymentRule);
        modelBuilder.Entity<CardPayment>();
        modelBuilder.Entity<Party>().HasKey(entity => entity.Id).HasUniqueRule(PartyRule);
        modelBuilder.Entity<Company>().ToTable("companies");
        modelBuilder.Entity<Asset>(asset =>
        {
            asset.UseTpcMappingStrategy();
            asset.HasKey(entity => entity.Id).HasUniqueRule(AssetRule);
        });
        modelBuilder.Entity<Vehicle>().ToTable("vehicles");
        modelBuilder.Entity<Ticket>().HasAlternateKey(entity => entity.Number).HasUniqueRule(TicketNumberRule);
    }

    /// <summary>An order with a caller-sent ID.</summary>
    internal sealed class Order
    {
        /// <summary>Gets the caller-sent ID.</summary>
        public Guid Id { get; init; }

        /// <summary>Gets the unique reference.</summary>
        public string Reference { get; init; } = Guid.NewGuid().ToString("N");

        /// <summary>Gets the owned lines.</summary>
        public List<OrderLine> Lines { get; } = [];
    }

    /// <summary>A line that its order owns.</summary>
    internal sealed class OrderLine
    {
        /// <summary>Gets the number of the line within its order.</summary>
        public int Number { get; init; }
    }

    /// <summary>An order without a rule on its key.</summary>
    internal sealed class DraftOrder
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; }
    }

    /// <summary>An order in another schema.</summary>
    internal sealed class ArchivedOrder
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; }
    }

    /// <summary>A contract that shares its table with its terms.</summary>
    internal sealed class Contract
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; }

        /// <summary>Gets the terms in the same row.</summary>
        public ContractTerms? Terms { get; init; }
    }

    /// <summary>The terms of a contract.</summary>
    internal sealed class ContractTerms
    {
        /// <summary>Gets the ID of the contract.</summary>
        public Guid Id { get; init; }

        /// <summary>Gets the text.</summary>
        public string Text { get; init; } = "text";
    }

    /// <summary>The base of one table for a hierarchy.</summary>
    internal class Payment
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; }
    }

    /// <summary>A derived type in the table of its base.</summary>
    internal sealed class CardPayment : Payment;

    /// <summary>The base of a table per type.</summary>
    internal class Party
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; }
    }

    /// <summary>A derived type with its own table.</summary>
    internal sealed class Company : Party;

    /// <summary>The base of a table per concrete type.</summary>
    internal abstract class Asset
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; }
    }

    /// <summary>A concrete type with its own table.</summary>
    internal sealed class Vehicle : Asset;

    /// <summary>A row with an alternate key.</summary>
    internal sealed class Ticket
    {
        /// <summary>Gets the ID.</summary>
        public Guid Id { get; init; } = Guid.NewGuid();

        /// <summary>Gets the alternate key.</summary>
        public Guid Number { get; init; }
    }
}
