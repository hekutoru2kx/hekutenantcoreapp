namespace Hekutenantcoreapp.Domain.Household.Entities;

// A record the phones keep a copy of. Its number says when it last changed, so a phone can ask for
// "everything after number N". HouseholdServiceBase.SaveAsync gives the numbers out.
public interface IHouseholdChange
{
    long ChangeNumber { get; set; }
}
