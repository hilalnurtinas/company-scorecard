namespace CompanyScorecard.Domain.Users;

/// <summary>Sabit dört rol: sahip · satış · finans · görüntüleyici.</summary>
public enum UserRole
{
    Owner = 1,
    Sales = 2,
    Finance = 3,
    Viewer = 4,
}
