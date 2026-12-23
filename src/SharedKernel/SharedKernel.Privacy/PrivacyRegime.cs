namespace SharedKernel.Privacy;

/// <summary>A data protection law that the operator states as applicable; it selects which list of rights a privacy notice shows.</summary>
public enum PrivacyRegime
{
    /// <summary>The General Data Protection Regulation, Regulation (EU) 2016/679.</summary>
    Gdpr = 0,

    /// <summary>The Lei Geral de Proteção de Dados Pessoais, Law 13.709/2018.</summary>
    Lgpd = 1,
}
