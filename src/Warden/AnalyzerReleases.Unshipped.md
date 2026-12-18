; Rules added since the last release.
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
WRD1006 | Performance | Warning | MultipleCollectionIncludesAnalyzer
WRD1007 | Performance | Warning | LoadedToUpdateOrDeleteAnalyzer
WRD2001 | Reliability | Warning | DbContextUsedConcurrentlyAnalyzer
WRD2002 | Reliability | Warning | DbContextCapturedBySingletonAnalyzer
WRD2003 | Reliability | Warning | UntranslatableQueryMemberAnalyzer
WRD2004 | Reliability | Warning | StaticHttpClientIgnoresDnsAnalyzer
WRD2005 | Reliability | Warning | MiddlewareOrderAnalyzer
WRD5008 | Security | Warning | OpenRedirectAnalyzer
WRD5009 | Security | Warning | EntityBoundFromRequestAnalyzer
WRD5010 | Security | Warning | ForwardedHeadersFromAnyoneAnalyzer
WRD5011 | Security | Warning | HttpsMetadataNotRequiredAnalyzer
WRD5012 | Security | Warning | ExceptionDetailsReturnedAnalyzer
WRD5013 | Security | Warning | ConnectionStringPasswordAnalyzer
