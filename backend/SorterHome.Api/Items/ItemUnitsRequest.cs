namespace SorterHome.Api.Items;

/// <summary>
/// The body of the operations take-out, put-back, use-inside and use-out: how many units. It must
/// be a JSON number; a text ("5") is rejected with a 400 on "$.units", like every number of the API.
/// </summary>
public sealed record ItemUnitsRequest(int? Units);
