from app.core.security import sign


def test_signature_matches_the_dotnet_client():
    """Aynı vektör RoTam.UnitTests/JobSearchTests.cs içinde de doğrulanır; iki taraf ayrışırsa testlerden biri düşer."""
    expected = "8545e7f590aaa9f3b5737059f8d29268988b17704674e691b70a902498351b3f"
    assert sign("k" * 32, "1798000000", "a" * 32, "POST", "/internal/v1/jobs?q=a%20b", '{"ad":"İş"}'.encode()) == expected
