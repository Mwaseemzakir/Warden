; Rules that have shipped in a released package.
; When a release goes out, move its rules here from AnalyzerReleases.Unshipped.md under a "## Release x.y.z" heading.
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 0.2.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
WRD1004 | Performance | Warning | SaveChangesInLoopAnalyzer
WRD1005 | Performance | Warning | HttpClientCreatedPerUseAnalyzer
WRD5005 | Security | Warning | HardCodedSigningKeyAnalyzer
WRD5006 | Security | Warning | SensitiveDataLoggingEnabledAnalyzer
WRD5007 | Security | Warning | DeveloperExceptionPageEnabledAnalyzer

## Release 0.1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
WRD1001 | Performance | Warning | QueryOperatorAfterMaterializationAnalyzer
WRD1002 | Performance | Warning | DelegateOnQueryableAnalyzer
WRD1003 | Performance | Warning | QueryInLoopAnalyzer
WRD5001 | Security | Warning | SqlBuiltFromStringsAnalyzer
WRD5002 | Security | Warning | CorsAnyOriginWithCredentialsAnalyzer
WRD5003 | Security | Warning | TokenValidationDisabledAnalyzer
WRD5004 | Security | Warning | CertificateValidationDisabledAnalyzer
