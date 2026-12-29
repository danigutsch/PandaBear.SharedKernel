namespace SharedKernel.CodeAnalysis;

/// <summary>
/// The identifiers of the analyzer rules from the .NET SDK, the trimmer, the public API analyzers and SharedKernel, for suppressions and
/// exemptions. Each constant is named after its value, and its summary is the title of the rule.
/// </summary>
public static class RuleIds
{
    /// <summary>Do not declare static members on generic types.</summary>
    public const string CA1000 = "CA1000";

    /// <summary>Types that own disposable fields should be disposable.</summary>
    public const string CA1001 = "CA1001";

    /// <summary>Do not expose generic lists.</summary>
    public const string CA1002 = "CA1002";

    /// <summary>Use generic event handler instances.</summary>
    public const string CA1003 = "CA1003";

    /// <summary>Avoid excessive parameters on generic types.</summary>
    public const string CA1005 = "CA1005";

    /// <summary>Enums should have zero value.</summary>
    public const string CA1008 = "CA1008";

    /// <summary>Generic interface should also be implemented.</summary>
    public const string CA1010 = "CA1010";

    /// <summary>Abstract types should not have public constructors.</summary>
    public const string CA1012 = "CA1012";

    /// <summary>Mark assemblies with CLSCompliant.</summary>
    public const string CA1014 = "CA1014";

    /// <summary>Mark assemblies with assembly version.</summary>
    public const string CA1016 = "CA1016";

    /// <summary>Mark assemblies with ComVisible.</summary>
    public const string CA1017 = "CA1017";

    /// <summary>Mark attributes with AttributeUsageAttribute.</summary>
    public const string CA1018 = "CA1018";

    /// <summary>Define accessors for attribute arguments.</summary>
    public const string CA1019 = "CA1019";

    /// <summary>Avoid out parameters.</summary>
    public const string CA1021 = "CA1021";

    /// <summary>Use properties where appropriate.</summary>
    public const string CA1024 = "CA1024";

    /// <summary>Mark enums with FlagsAttribute.</summary>
    public const string CA1027 = "CA1027";

    /// <summary>Enum Storage should be Int32.</summary>
    public const string CA1028 = "CA1028";

    /// <summary>Use events where appropriate.</summary>
    public const string CA1030 = "CA1030";

    /// <summary>Do not catch general exception types.</summary>
    public const string CA1031 = "CA1031";

    /// <summary>Implement standard exception constructors.</summary>
    public const string CA1032 = "CA1032";

    /// <summary>Interface methods should be callable by child types.</summary>
    public const string CA1033 = "CA1033";

    /// <summary>Nested types should not be visible.</summary>
    public const string CA1034 = "CA1034";

    /// <summary>Override methods on comparable types.</summary>
    public const string CA1036 = "CA1036";

    /// <summary>Avoid empty interfaces.</summary>
    public const string CA1040 = "CA1040";

    /// <summary>Provide ObsoleteAttribute message.</summary>
    public const string CA1041 = "CA1041";

    /// <summary>Use Integral Or String Argument For Indexers.</summary>
    public const string CA1043 = "CA1043";

    /// <summary>Properties should not be write only.</summary>
    public const string CA1044 = "CA1044";

    /// <summary>Do not pass types by reference.</summary>
    public const string CA1045 = "CA1045";

    /// <summary>Do not overload equality operator on reference types.</summary>
    public const string CA1046 = "CA1046";

    /// <summary>Do not declare protected member in sealed type.</summary>
    public const string CA1047 = "CA1047";

    /// <summary>Declare types in namespaces.</summary>
    public const string CA1050 = "CA1050";

    /// <summary>Do not declare visible instance fields.</summary>
    public const string CA1051 = "CA1051";

    /// <summary>Static holder types should be Static or NotInheritable.</summary>
    public const string CA1052 = "CA1052";

    /// <summary>URI-like parameters should not be strings.</summary>
    public const string CA1054 = "CA1054";

    /// <summary>URI-like return values should not be strings.</summary>
    public const string CA1055 = "CA1055";

    /// <summary>URI-like properties should not be strings.</summary>
    public const string CA1056 = "CA1056";

    /// <summary>Types should not extend certain base types.</summary>
    public const string CA1058 = "CA1058";

    /// <summary>Move pinvokes to native methods class.</summary>
    public const string CA1060 = "CA1060";

    /// <summary>Do not hide base class methods.</summary>
    public const string CA1061 = "CA1061";

    /// <summary>Validate arguments of public methods.</summary>
    public const string CA1062 = "CA1062";

    /// <summary>Implement IDisposable Correctly.</summary>
    public const string CA1063 = "CA1063";

    /// <summary>Exceptions should be public.</summary>
    public const string CA1064 = "CA1064";

    /// <summary>Do not raise exceptions in unexpected locations.</summary>
    public const string CA1065 = "CA1065";

    /// <summary>Implement IEquatable when overriding Object.Equals.</summary>
    public const string CA1066 = "CA1066";

    /// <summary>Override Object.Equals(object) when implementing IEquatable&lt;T&gt;.</summary>
    public const string CA1067 = "CA1067";

    /// <summary>CancellationToken parameters must come last.</summary>
    public const string CA1068 = "CA1068";

    /// <summary>Enums values should not be duplicated.</summary>
    public const string CA1069 = "CA1069";

    /// <summary>Do not declare event fields as virtual.</summary>
    public const string CA1070 = "CA1070";

    /// <summary>Avoid using cref tags with a prefix.</summary>
    public const string CA1200 = "CA1200";

    /// <summary>Do not pass literals as localized parameters.</summary>
    public const string CA1303 = "CA1303";

    /// <summary>Specify CultureInfo.</summary>
    public const string CA1304 = "CA1304";

    /// <summary>Specify IFormatProvider.</summary>
    public const string CA1305 = "CA1305";

    /// <summary>Specify StringComparison for clarity.</summary>
    public const string CA1307 = "CA1307";

    /// <summary>Normalize strings to uppercase.</summary>
    public const string CA1308 = "CA1308";

    /// <summary>Use ordinal string comparison.</summary>
    public const string CA1309 = "CA1309";

    /// <summary>Specify StringComparison for correctness.</summary>
    public const string CA1310 = "CA1310";

    /// <summary>Specify a culture or use an invariant version.</summary>
    public const string CA1311 = "CA1311";

    /// <summary>P/Invokes should not be visible.</summary>
    public const string CA1401 = "CA1401";

    /// <summary>Validate platform compatibility.</summary>
    public const string CA1416 = "CA1416";

    /// <summary>Do not use 'OutAttribute' on string parameters for P/Invokes.</summary>
    public const string CA1417 = "CA1417";

    /// <summary>Use valid platform string.</summary>
    public const string CA1418 = "CA1418";

    /// <summary>Provide a parameterless constructor that is as visible as the containing type for concrete types derived from 'System.Runtime.InteropServices.SafeHandle'.</summary>
    public const string CA1419 = "CA1419";

    /// <summary>Property, type, or attribute requires runtime marshalling.</summary>
    public const string CA1420 = "CA1420";

    /// <summary>This method uses runtime marshalling even when the 'DisableRuntimeMarshallingAttribute' is applied.</summary>
    public const string CA1421 = "CA1421";

    /// <summary>Validate platform compatibility.</summary>
    public const string CA1422 = "CA1422";

    /// <summary>Avoid excessive inheritance.</summary>
    public const string CA1501 = "CA1501";

    /// <summary>Avoid excessive complexity.</summary>
    public const string CA1502 = "CA1502";

    /// <summary>Avoid unmaintainable code.</summary>
    public const string CA1505 = "CA1505";

    /// <summary>Avoid excessive class coupling.</summary>
    public const string CA1506 = "CA1506";

    /// <summary>Use nameof to express symbol names.</summary>
    public const string CA1507 = "CA1507";

    /// <summary>Avoid dead conditional code.</summary>
    public const string CA1508 = "CA1508";

    /// <summary>Invalid entry in code metrics rule specification file.</summary>
    public const string CA1509 = "CA1509";

    /// <summary>Use ArgumentNullException throw helper.</summary>
    public const string CA1510 = "CA1510";

    /// <summary>Use ArgumentException throw helper.</summary>
    public const string CA1511 = "CA1511";

    /// <summary>Use ArgumentOutOfRangeException throw helper.</summary>
    public const string CA1512 = "CA1512";

    /// <summary>Use ObjectDisposedException throw helper.</summary>
    public const string CA1513 = "CA1513";

    /// <summary>Avoid redundant length argument.</summary>
    public const string CA1514 = "CA1514";

    /// <summary>Consider making public types internal.</summary>
    public const string CA1515 = "CA1515";

    /// <summary>Use cross-platform intrinsics.</summary>
    public const string CA1516 = "CA1516";

    /// <summary>Use 'ReadOnlySpan&lt;T&gt;' or 'ReadOnlyMemory&lt;T&gt;' instead of 'Span&lt;T&gt;' or 'Memory&lt;T&gt;'.</summary>
    public const string CA1517 = "CA1517";

    /// <summary>Do not name enum values 'Reserved'.</summary>
    public const string CA1700 = "CA1700";

    /// <summary>Identifiers should not contain underscores.</summary>
    public const string CA1707 = "CA1707";

    /// <summary>Identifiers should differ by more than case.</summary>
    public const string CA1708 = "CA1708";

    /// <summary>Identifiers should have correct suffix.</summary>
    public const string CA1710 = "CA1710";

    /// <summary>Identifiers should not have incorrect suffix.</summary>
    public const string CA1711 = "CA1711";

    /// <summary>Do not prefix enum values with type name.</summary>
    public const string CA1712 = "CA1712";

    /// <summary>Events should not have 'Before' or 'After' prefix.</summary>
    public const string CA1713 = "CA1713";

    /// <summary>Identifiers should have correct prefix.</summary>
    public const string CA1715 = "CA1715";

    /// <summary>Identifiers should not match keywords.</summary>
    public const string CA1716 = "CA1716";

    /// <summary>Identifier contains type name.</summary>
    public const string CA1720 = "CA1720";

    /// <summary>Property names should not match get methods.</summary>
    public const string CA1721 = "CA1721";

    /// <summary>Type names should not match namespaces.</summary>
    public const string CA1724 = "CA1724";

    /// <summary>Parameter names should match base declaration.</summary>
    public const string CA1725 = "CA1725";

    /// <summary>Use PascalCase for named placeholders.</summary>
    public const string CA1727 = "CA1727";

    /// <summary>Use literals where appropriate.</summary>
    public const string CA1802 = "CA1802";

    /// <summary>Do not initialize unnecessarily.</summary>
    public const string CA1805 = "CA1805";

    /// <summary>Do not ignore method results.</summary>
    public const string CA1806 = "CA1806";

    /// <summary>Initialize reference type static fields inline.</summary>
    public const string CA1810 = "CA1810";

    /// <summary>Avoid uninstantiated internal classes.</summary>
    public const string CA1812 = "CA1812";

    /// <summary>Avoid unsealed attributes.</summary>
    public const string CA1813 = "CA1813";

    /// <summary>Prefer jagged arrays over multidimensional.</summary>
    public const string CA1814 = "CA1814";

    /// <summary>Override equals and operator equals on value types.</summary>
    public const string CA1815 = "CA1815";

    /// <summary>Dispose methods should call SuppressFinalize.</summary>
    public const string CA1816 = "CA1816";

    /// <summary>Properties should not return arrays.</summary>
    public const string CA1819 = "CA1819";

    /// <summary>Test for empty strings using string length.</summary>
    public const string CA1820 = "CA1820";

    /// <summary>Remove empty Finalizers.</summary>
    public const string CA1821 = "CA1821";

    /// <summary>Mark members as static.</summary>
    public const string CA1822 = "CA1822";

    /// <summary>Avoid unused private fields.</summary>
    public const string CA1823 = "CA1823";

    /// <summary>Mark assemblies with NeutralResourcesLanguageAttribute.</summary>
    public const string CA1824 = "CA1824";

    /// <summary>Avoid zero-length array allocations.</summary>
    public const string CA1825 = "CA1825";

    /// <summary>Do not use Enumerable methods on indexable collections.</summary>
    public const string CA1826 = "CA1826";

    /// <summary>Do not use Count() or LongCount() when Any() can be used.</summary>
    public const string CA1827 = "CA1827";

    /// <summary>Do not use CountAsync() or LongCountAsync() when AnyAsync() can be used.</summary>
    public const string CA1828 = "CA1828";

    /// <summary>Use Length/Count property instead of Count() when available.</summary>
    public const string CA1829 = "CA1829";

    /// <summary>Prefer strongly-typed Append and Insert method overloads on StringBuilder.</summary>
    public const string CA1830 = "CA1830";

    /// <summary>Use AsSpan or AsMemory instead of Range-based indexers when appropriate.</summary>
    public const string CA1831 = "CA1831";

    /// <summary>Use AsSpan or AsMemory instead of Range-based indexers when appropriate.</summary>
    public const string CA1832 = "CA1832";

    /// <summary>Use AsSpan or AsMemory instead of Range-based indexers when appropriate.</summary>
    public const string CA1833 = "CA1833";

    /// <summary>Consider using 'StringBuilder.Append(char)' when applicable.</summary>
    public const string CA1834 = "CA1834";

    /// <summary>Prefer the 'Memory'-based overloads for 'ReadAsync' and 'WriteAsync'.</summary>
    public const string CA1835 = "CA1835";

    /// <summary>Prefer IsEmpty over Count.</summary>
    public const string CA1836 = "CA1836";

    /// <summary>Use 'Environment.ProcessId'.</summary>
    public const string CA1837 = "CA1837";

    /// <summary>Avoid 'StringBuilder' parameters for P/Invokes.</summary>
    public const string CA1838 = "CA1838";

    /// <summary>Use 'Environment.ProcessPath'.</summary>
    public const string CA1839 = "CA1839";

    /// <summary>Use 'Environment.CurrentManagedThreadId'.</summary>
    public const string CA1840 = "CA1840";

    /// <summary>Prefer Dictionary.Contains methods.</summary>
    public const string CA1841 = "CA1841";

    /// <summary>Do not use 'WhenAll' with a single task.</summary>
    public const string CA1842 = "CA1842";

    /// <summary>Do not use 'WaitAll' with a single task.</summary>
    public const string CA1843 = "CA1843";

    /// <summary>Provide memory-based overrides of async methods when subclassing 'Stream'.</summary>
    public const string CA1844 = "CA1844";

    /// <summary>Use span-based 'string.Concat'.</summary>
    public const string CA1845 = "CA1845";

    /// <summary>Prefer 'AsSpan' over 'Substring'.</summary>
    public const string CA1846 = "CA1846";

    /// <summary>Use char literal for a single character lookup.</summary>
    public const string CA1847 = "CA1847";

    /// <summary>Use the LoggerMessage delegates.</summary>
    public const string CA1848 = "CA1848";

    /// <summary>Call async methods when in an async method.</summary>
    public const string CA1849 = "CA1849";

    /// <summary>Prefer static 'HashData' method over 'ComputeHash'.</summary>
    public const string CA1850 = "CA1850";

    /// <summary>Possible multiple enumerations of 'IEnumerable' collection.</summary>
    public const string CA1851 = "CA1851";

    /// <summary>Seal internal types.</summary>
    public const string CA1852 = "CA1852";

    /// <summary>Unnecessary call to 'Dictionary.ContainsKey(key)'.</summary>
    public const string CA1853 = "CA1853";

    /// <summary>Prefer the 'IDictionary.TryGetValue(TKey, out TValue)' method.</summary>
    public const string CA1854 = "CA1854";

    /// <summary>Prefer 'Clear' over 'Fill'.</summary>
    public const string CA1855 = "CA1855";

    /// <summary>Incorrect usage of ConstantExpected attribute.</summary>
    public const string CA1856 = "CA1856";

    /// <summary>A constant is expected for the parameter.</summary>
    public const string CA1857 = "CA1857";

    /// <summary>Use 'StartsWith' instead of 'IndexOf'.</summary>
    public const string CA1858 = "CA1858";

    /// <summary>Use concrete types when possible for improved performance.</summary>
    public const string CA1859 = "CA1859";

    /// <summary>Avoid using 'Enumerable.Any()' extension method.</summary>
    public const string CA1860 = "CA1860";

    /// <summary>Avoid constant arrays as arguments.</summary>
    public const string CA1861 = "CA1861";

    /// <summary>Use the 'StringComparison' method overloads to perform case-insensitive string comparisons.</summary>
    public const string CA1862 = "CA1862";

    /// <summary>Use 'CompositeFormat'.</summary>
    public const string CA1863 = "CA1863";

    /// <summary>Prefer the 'IDictionary.TryAdd(TKey, TValue)' method.</summary>
    public const string CA1864 = "CA1864";

    /// <summary>Use char overload.</summary>
    public const string CA1865 = "CA1865";

    /// <summary>Use char overload.</summary>
    public const string CA1866 = "CA1866";

    /// <summary>Use char overload.</summary>
    public const string CA1867 = "CA1867";

    /// <summary>Unnecessary call to 'Contains(item)'.</summary>
    public const string CA1868 = "CA1868";

    /// <summary>Cache and reuse 'JsonSerializerOptions' instances.</summary>
    public const string CA1869 = "CA1869";

    /// <summary>Use a cached 'SearchValues' instance.</summary>
    public const string CA1870 = "CA1870";

    /// <summary>Do not pass a nullable struct to 'ArgumentNullException.ThrowIfNull'.</summary>
    public const string CA1871 = "CA1871";

    /// <summary>Prefer 'Convert.ToHexString' and 'Convert.ToHexStringLower' over call chains based on 'BitConverter.ToString'.</summary>
    public const string CA1872 = "CA1872";

    /// <summary>Avoid potentially expensive logging.</summary>
    public const string CA1873 = "CA1873";

    /// <summary>Use 'Regex.IsMatch'.</summary>
    public const string CA1874 = "CA1874";

    /// <summary>Use 'Regex.Count'.</summary>
    public const string CA1875 = "CA1875";

    /// <summary>Do not use 'AsParallel' in 'foreach'.</summary>
    public const string CA1876 = "CA1876";

    /// <summary>Collapse consecutive Path.Combine or Path.Join operations.</summary>
    public const string CA1877 = "CA1877";

    /// <summary>Dispose objects before losing scope.</summary>
    public const string CA2000 = "CA2000";

    /// <summary>Do not lock on objects with weak identity.</summary>
    public const string CA2002 = "CA2002";

    /// <summary>Consider calling ConfigureAwait on the awaited task.</summary>
    public const string CA2007 = "CA2007";

    /// <summary>Do not create tasks without passing a TaskScheduler.</summary>
    public const string CA2008 = "CA2008";

    /// <summary>Do not call ToImmutableCollection on an ImmutableCollection value.</summary>
    public const string CA2009 = "CA2009";

    /// <summary>Avoid infinite recursion.</summary>
    public const string CA2011 = "CA2011";

    /// <summary>Use ValueTasks correctly.</summary>
    public const string CA2012 = "CA2012";

    /// <summary>Do not use ReferenceEquals with value types.</summary>
    public const string CA2013 = "CA2013";

    /// <summary>Do not use stackalloc in loops.</summary>
    public const string CA2014 = "CA2014";

    /// <summary>Do not define finalizers for types derived from MemoryManager&lt;T&gt;.</summary>
    public const string CA2015 = "CA2015";

    /// <summary>Forward the 'CancellationToken' parameter to methods.</summary>
    public const string CA2016 = "CA2016";

    /// <summary>Parameter count mismatch.</summary>
    public const string CA2017 = "CA2017";

    /// <summary>'Buffer.BlockCopy' expects the number of bytes to be copied for the 'count' argument.</summary>
    public const string CA2018 = "CA2018";

    /// <summary>Improper 'ThreadStatic' field initialization.</summary>
    public const string CA2019 = "CA2019";

    /// <summary>Prevent behavioral change.</summary>
    public const string CA2020 = "CA2020";

    /// <summary>Do not call Enumerable.Cast&lt;T&gt; or Enumerable.OfType&lt;T&gt; with incompatible types.</summary>
    public const string CA2021 = "CA2021";

    /// <summary>Avoid inexact read with 'Stream.Read'.</summary>
    public const string CA2022 = "CA2022";

    /// <summary>Invalid braces in message template.</summary>
    public const string CA2023 = "CA2023";

    /// <summary>Do not use 'StreamReader.EndOfStream' in async methods.</summary>
    public const string CA2024 = "CA2024";

    /// <summary>Do not pass 'IDisposable' instances into unawaited tasks.</summary>
    public const string CA2025 = "CA2025";

    /// <summary>Prefer JsonElement.Parse over JsonDocument.Parse().RootElement.</summary>
    public const string CA2026 = "CA2026";

    /// <summary>Cancel Task.Delay after Task.WhenAny completes.</summary>
    public const string CA2027 = "CA2027";

    /// <summary>Avoid redundant 'Regex.IsMatch' call before 'Regex.Match'.</summary>
    public const string CA2028 = "CA2028";

    /// <summary>Review SQL queries for security vulnerabilities.</summary>
    public const string CA2100 = "CA2100";

    /// <summary>Specify marshaling for P/Invoke string arguments.</summary>
    public const string CA2101 = "CA2101";

    /// <summary>Seal methods that satisfy private interfaces.</summary>
    public const string CA2119 = "CA2119";

    /// <summary>Do Not Catch Corrupted State Exceptions.</summary>
    public const string CA2153 = "CA2153";

    /// <summary>Rethrow to preserve stack details.</summary>
    public const string CA2200 = "CA2200";

    /// <summary>Do not raise reserved exception types.</summary>
    public const string CA2201 = "CA2201";

    /// <summary>Initialize value type static fields inline.</summary>
    public const string CA2207 = "CA2207";

    /// <summary>Instantiate argument exceptions correctly.</summary>
    public const string CA2208 = "CA2208";

    /// <summary>Non-constant fields should not be visible.</summary>
    public const string CA2211 = "CA2211";

    /// <summary>Disposable fields should be disposed.</summary>
    public const string CA2213 = "CA2213";

    /// <summary>Do not call overridable methods in constructors.</summary>
    public const string CA2214 = "CA2214";

    /// <summary>Dispose methods should call base class dispose.</summary>
    public const string CA2215 = "CA2215";

    /// <summary>Disposable types should declare finalizer.</summary>
    public const string CA2216 = "CA2216";

    /// <summary>Do not mark enums with FlagsAttribute.</summary>
    public const string CA2217 = "CA2217";

    /// <summary>Do not raise exceptions in finally clauses.</summary>
    public const string CA2219 = "CA2219";

    /// <summary>Operator overloads have named alternates.</summary>
    public const string CA2225 = "CA2225";

    /// <summary>Operators should have symmetrical overloads.</summary>
    public const string CA2226 = "CA2226";

    /// <summary>Collection properties should be read only.</summary>
    public const string CA2227 = "CA2227";

    /// <summary>Overload operator equals on overriding value type Equals.</summary>
    public const string CA2231 = "CA2231";

    /// <summary>Pass system uri objects instead of strings.</summary>
    public const string CA2234 = "CA2234";

    /// <summary>Mark all non-serializable fields.</summary>
    public const string CA2235 = "CA2235";

    /// <summary>Mark ISerializable types with serializable.</summary>
    public const string CA2237 = "CA2237";

    /// <summary>Provide correct arguments to formatting methods.</summary>
    public const string CA2241 = "CA2241";

    /// <summary>Test for NaN correctly.</summary>
    public const string CA2242 = "CA2242";

    /// <summary>Attribute string literals should parse correctly.</summary>
    public const string CA2243 = "CA2243";

    /// <summary>Do not duplicate indexed element initializations.</summary>
    public const string CA2244 = "CA2244";

    /// <summary>Do not assign a property to itself.</summary>
    public const string CA2245 = "CA2245";

    /// <summary>Assigning symbol and its member in the same statement.</summary>
    public const string CA2246 = "CA2246";

    /// <summary>Argument passed to TaskCompletionSource constructor should be TaskCreationOptions enum instead of TaskContinuationOptions enum.</summary>
    public const string CA2247 = "CA2247";

    /// <summary>Provide correct 'enum' argument to 'Enum.HasFlag'.</summary>
    public const string CA2248 = "CA2248";

    /// <summary>Consider using 'string.Contains' instead of 'string.IndexOf'.</summary>
    public const string CA2249 = "CA2249";

    /// <summary>Use 'ThrowIfCancellationRequested'.</summary>
    public const string CA2250 = "CA2250";

    /// <summary>Use 'string.Equals'.</summary>
    public const string CA2251 = "CA2251";

    /// <summary>This API requires opting into preview features.</summary>
    public const string CA2252 = "CA2252";

    /// <summary>Named placeholders should not be numeric values.</summary>
    public const string CA2253 = "CA2253";

    /// <summary>Template should be a static expression.</summary>
    public const string CA2254 = "CA2254";

    /// <summary>The 'ModuleInitializer' attribute should not be used in libraries.</summary>
    public const string CA2255 = "CA2255";

    /// <summary>All members declared in parent interfaces must have an implementation in a DynamicInterfaceCastableImplementation-attributed interface.</summary>
    public const string CA2256 = "CA2256";

    /// <summary>Members defined on an interface with the 'DynamicInterfaceCastableImplementationAttribute' should be 'static'.</summary>
    public const string CA2257 = "CA2257";

    /// <summary>Providing a 'DynamicInterfaceCastableImplementation' interface in Visual Basic is unsupported.</summary>
    public const string CA2258 = "CA2258";

    /// <summary>'ThreadStatic' only affects static fields.</summary>
    public const string CA2259 = "CA2259";

    /// <summary>Use correct type parameter.</summary>
    public const string CA2260 = "CA2260";

    /// <summary>Do not use ConfigureAwaitOptions.SuppressThrowing with Task&lt;TResult&gt;.</summary>
    public const string CA2261 = "CA2261";

    /// <summary>Set 'MaxResponseHeadersLength' properly.</summary>
    public const string CA2262 = "CA2262";

    /// <summary>Prefer generic overload when type is known.</summary>
    public const string CA2263 = "CA2263";

    /// <summary>Do not pass a non-nullable value to 'ArgumentNullException.ThrowIfNull'.</summary>
    public const string CA2264 = "CA2264";

    /// <summary>Do not compare Span&lt;T&gt; to 'null' or 'default'.</summary>
    public const string CA2265 = "CA2265";

    /// <summary>File-based program entry point should start with '#!'.</summary>
    public const string CA2266 = "CA2266";

    /// <summary>Quote whitespace in file-based program directive values.</summary>
    public const string CA2267 = "CA2267";

    /// <summary>Do not use insecure deserializer BinaryFormatter.</summary>
    public const string CA2300 = "CA2300";

    /// <summary>Do not call BinaryFormatter.Deserialize without first setting BinaryFormatter.Binder.</summary>
    public const string CA2301 = "CA2301";

    /// <summary>Ensure BinaryFormatter.Binder is set before calling BinaryFormatter.Deserialize.</summary>
    public const string CA2302 = "CA2302";

    /// <summary>Do not use insecure deserializer LosFormatter.</summary>
    public const string CA2305 = "CA2305";

    /// <summary>Do not use insecure deserializer NetDataContractSerializer.</summary>
    public const string CA2310 = "CA2310";

    /// <summary>Do not deserialize without first setting NetDataContractSerializer.Binder.</summary>
    public const string CA2311 = "CA2311";

    /// <summary>Ensure NetDataContractSerializer.Binder is set before deserializing.</summary>
    public const string CA2312 = "CA2312";

    /// <summary>Do not use insecure deserializer ObjectStateFormatter.</summary>
    public const string CA2315 = "CA2315";

    /// <summary>Do not deserialize with JavaScriptSerializer using a SimpleTypeResolver.</summary>
    public const string CA2321 = "CA2321";

    /// <summary>Ensure JavaScriptSerializer is not initialized with SimpleTypeResolver before deserializing.</summary>
    public const string CA2322 = "CA2322";

    /// <summary>Do not use TypeNameHandling values other than None.</summary>
    public const string CA2326 = "CA2326";

    /// <summary>Do not use insecure JsonSerializerSettings.</summary>
    public const string CA2327 = "CA2327";

    /// <summary>Ensure that JsonSerializerSettings are secure.</summary>
    public const string CA2328 = "CA2328";

    /// <summary>Do not deserialize with JsonSerializer using an insecure configuration.</summary>
    public const string CA2329 = "CA2329";

    /// <summary>Ensure that JsonSerializer has a secure configuration when deserializing.</summary>
    public const string CA2330 = "CA2330";

    /// <summary>Do not use DataTable.ReadXml() with untrusted data.</summary>
    public const string CA2350 = "CA2350";

    /// <summary>Do not use DataSet.ReadXml() with untrusted data.</summary>
    public const string CA2351 = "CA2351";

    /// <summary>Unsafe DataSet or DataTable in serializable type can be vulnerable to remote code execution attacks.</summary>
    public const string CA2352 = "CA2352";

    /// <summary>Unsafe DataSet or DataTable in serializable type.</summary>
    public const string CA2353 = "CA2353";

    /// <summary>Unsafe DataSet or DataTable in deserialized object graph can be vulnerable to remote code execution attacks.</summary>
    public const string CA2354 = "CA2354";

    /// <summary>Unsafe DataSet or DataTable type found in deserializable object graph.</summary>
    public const string CA2355 = "CA2355";

    /// <summary>Unsafe DataSet or DataTable type in web deserializable object graph.</summary>
    public const string CA2356 = "CA2356";

    /// <summary>Ensure auto-generated class containing DataSet.ReadXml() is not used with untrusted data.</summary>
    public const string CA2361 = "CA2361";

    /// <summary>Unsafe DataSet or DataTable in auto-generated serializable type can be vulnerable to remote code execution attacks.</summary>
    public const string CA2362 = "CA2362";

    /// <summary>Review code for SQL injection vulnerabilities.</summary>
    public const string CA3001 = "CA3001";

    /// <summary>Review code for XSS vulnerabilities.</summary>
    public const string CA3002 = "CA3002";

    /// <summary>Review code for file path injection vulnerabilities.</summary>
    public const string CA3003 = "CA3003";

    /// <summary>Review code for information disclosure vulnerabilities.</summary>
    public const string CA3004 = "CA3004";

    /// <summary>Review code for LDAP injection vulnerabilities.</summary>
    public const string CA3005 = "CA3005";

    /// <summary>Review code for process command injection vulnerabilities.</summary>
    public const string CA3006 = "CA3006";

    /// <summary>Review code for open redirect vulnerabilities.</summary>
    public const string CA3007 = "CA3007";

    /// <summary>Review code for XPath injection vulnerabilities.</summary>
    public const string CA3008 = "CA3008";

    /// <summary>Review code for XML injection vulnerabilities.</summary>
    public const string CA3009 = "CA3009";

    /// <summary>Review code for XAML injection vulnerabilities.</summary>
    public const string CA3010 = "CA3010";

    /// <summary>Review code for DLL injection vulnerabilities.</summary>
    public const string CA3011 = "CA3011";

    /// <summary>Review code for regex injection vulnerabilities.</summary>
    public const string CA3012 = "CA3012";

    /// <summary>Do Not Add Schema By URL.</summary>
    public const string CA3061 = "CA3061";

    /// <summary>Insecure DTD processing in XML.</summary>
    public const string CA3075 = "CA3075";

    /// <summary>Insecure XSLT script processing.</summary>
    public const string CA3076 = "CA3076";

    /// <summary>Insecure Processing in API Design, XmlDocument and XmlTextReader.</summary>
    public const string CA3077 = "CA3077";

    /// <summary>Mark Verb Handlers With Validate Antiforgery Token.</summary>
    public const string CA3147 = "CA3147";

    /// <summary>Do Not Use Weak Cryptographic Algorithms.</summary>
    public const string CA5350 = "CA5350";

    /// <summary>Do Not Use Broken Cryptographic Algorithms.</summary>
    public const string CA5351 = "CA5351";

    /// <summary>Review cipher mode usage with cryptography experts.</summary>
    public const string CA5358 = "CA5358";

    /// <summary>Do Not Disable Certificate Validation.</summary>
    public const string CA5359 = "CA5359";

    /// <summary>Do Not Call Dangerous Methods In Deserialization.</summary>
    public const string CA5360 = "CA5360";

    /// <summary>Do Not Disable SChannel Use of Strong Crypto.</summary>
    public const string CA5361 = "CA5361";

    /// <summary>Potential reference cycle in deserialized object graph.</summary>
    public const string CA5362 = "CA5362";

    /// <summary>Do Not Disable Request Validation.</summary>
    public const string CA5363 = "CA5363";

    /// <summary>Do Not Use Deprecated Security Protocols.</summary>
    public const string CA5364 = "CA5364";

    /// <summary>Do Not Disable HTTP Header Checking.</summary>
    public const string CA5365 = "CA5365";

    /// <summary>Use XmlReader for 'DataSet.ReadXml()'.</summary>
    public const string CA5366 = "CA5366";

    /// <summary>Do Not Serialize Types With Pointer Fields.</summary>
    public const string CA5367 = "CA5367";

    /// <summary>Set ViewStateUserKey For Classes Derived From Page.</summary>
    public const string CA5368 = "CA5368";

    /// <summary>Use XmlReader for 'XmlSerializer.Deserialize()'.</summary>
    public const string CA5369 = "CA5369";

    /// <summary>Use XmlReader for XmlValidatingReader constructor.</summary>
    public const string CA5370 = "CA5370";

    /// <summary>Use XmlReader for 'XmlSchema.Read()'.</summary>
    public const string CA5371 = "CA5371";

    /// <summary>Use XmlReader for XPathDocument constructor.</summary>
    public const string CA5372 = "CA5372";

    /// <summary>Do not use obsolete key derivation function.</summary>
    public const string CA5373 = "CA5373";

    /// <summary>Do Not Use XslTransform.</summary>
    public const string CA5374 = "CA5374";

    /// <summary>Do Not Use Account Shared Access Signature.</summary>
    public const string CA5375 = "CA5375";

    /// <summary>Use SharedAccessProtocol HttpsOnly.</summary>
    public const string CA5376 = "CA5376";

    /// <summary>Use Container Level Access Policy.</summary>
    public const string CA5377 = "CA5377";

    /// <summary>Do not disable ServicePointManagerSecurityProtocols.</summary>
    public const string CA5378 = "CA5378";

    /// <summary>Ensure Key Derivation Function algorithm is sufficiently strong.</summary>
    public const string CA5379 = "CA5379";

    /// <summary>Do Not Add Certificates To Root Store.</summary>
    public const string CA5380 = "CA5380";

    /// <summary>Ensure Certificates Are Not Added To Root Store.</summary>
    public const string CA5381 = "CA5381";

    /// <summary>Use Secure Cookies In ASP.NET Core.</summary>
    public const string CA5382 = "CA5382";

    /// <summary>Ensure Use Secure Cookies In ASP.NET Core.</summary>
    public const string CA5383 = "CA5383";

    /// <summary>Do Not Use Digital Signature Algorithm (DSA).</summary>
    public const string CA5384 = "CA5384";

    /// <summary>Use Rivest-Shamir-Adleman (RSA) Algorithm With Sufficient Key Size.</summary>
    public const string CA5385 = "CA5385";

    /// <summary>Avoid hardcoding SecurityProtocolType value.</summary>
    public const string CA5386 = "CA5386";

    /// <summary>Do Not Use Weak Key Derivation Function With Insufficient Iteration Count.</summary>
    public const string CA5387 = "CA5387";

    /// <summary>Ensure Sufficient Iteration Count When Using Weak Key Derivation Function.</summary>
    public const string CA5388 = "CA5388";

    /// <summary>Do Not Add Archive Item's Path To The Target File System Path.</summary>
    public const string CA5389 = "CA5389";

    /// <summary>Do not hard-code encryption key.</summary>
    public const string CA5390 = "CA5390";

    /// <summary>Use antiforgery tokens in ASP.NET Core MVC controllers.</summary>
    public const string CA5391 = "CA5391";

    /// <summary>Use DefaultDllImportSearchPaths attribute for P/Invokes.</summary>
    public const string CA5392 = "CA5392";

    /// <summary>Do not use unsafe DllImportSearchPath value.</summary>
    public const string CA5393 = "CA5393";

    /// <summary>Do not use insecure randomness.</summary>
    public const string CA5394 = "CA5394";

    /// <summary>Miss HttpVerb attribute for action methods.</summary>
    public const string CA5395 = "CA5395";

    /// <summary>Set HttpOnly to true for HttpCookie.</summary>
    public const string CA5396 = "CA5396";

    /// <summary>Do not use deprecated SslProtocols values.</summary>
    public const string CA5397 = "CA5397";

    /// <summary>Avoid hardcoded SslProtocols values.</summary>
    public const string CA5398 = "CA5398";

    /// <summary>HttpClients should enable certificate revocation list checks.</summary>
    public const string CA5399 = "CA5399";

    /// <summary>Ensure HttpClient certificate revocation list check is not disabled.</summary>
    public const string CA5400 = "CA5400";

    /// <summary>Do not use CreateEncryptor with non-default IV.</summary>
    public const string CA5401 = "CA5401";

    /// <summary>Use CreateEncryptor with the default IV.</summary>
    public const string CA5402 = "CA5402";

    /// <summary>Do not hard-code certificate.</summary>
    public const string CA5403 = "CA5403";

    /// <summary>Do not disable token validation checks.</summary>
    public const string CA5404 = "CA5404";

    /// <summary>Do not always skip token validation in delegates.</summary>
    public const string CA5405 = "CA5405";

    /// <summary>Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code.</summary>
    public const string IL2026 = "IL2026";

    /// <summary>The value passed as the assembly name or type name to the CreateInstance method can't be statically analyzed.</summary>
    public const string IL2032 = "IL2032";

    /// <summary>The 'DynamicallyAccessedMembersAttribute' is not allowed on methods. It is allowed on method return value or method parameters.</summary>
    public const string IL2041 = "IL2041";

    /// <summary>'DynamicallyAccessedMembersAttribute' on property conflicts with the same attribute on its accessor.</summary>
    public const string IL2043 = "IL2043";

    /// <summary>'RequiresUnreferencedCodeAttribute' annotations must match across all interface implementations or overrides.</summary>
    public const string IL2046 = "IL2046";

    /// <summary>Correctness of COM interop cannot be guaranteed after trimming. Interfaces and interface members might be removed.</summary>
    public const string IL2050 = "IL2050";

    /// <summary>Either the type on which the MakeGenericType is called can't be statically determined, or the type parameters to be used for generic arguments can't be statically determined.</summary>
    public const string IL2055 = "IL2055";

    /// <summary>Unrecognized value passed to the parameter of method. It's not possible to guarantee the availability of the target type.</summary>
    public const string IL2057 = "IL2057";

    /// <summary>Parameters passed to method cannot be analyzed. Consider using methods 'System.Type.GetType' and System.Activator.CreateInstance instead.</summary>
    public const string IL2058 = "IL2058";

    /// <summary>The type passed to the RunClassConstructor is not statically known, Trimmer can't make sure that its static constructor is available.</summary>
    public const string IL2059 = "IL2059";

    /// <summary>Call to 'System.Reflection.MethodInfo.MakeGenericMethod' can not be statically analyzed. It's not possible to guarantee the availability of requirements of the generic method.</summary>
    public const string IL2060 = "IL2060";

    /// <summary>The parameter of method has a DynamicallyAccessedMembersAttribute, but the value passed to it can not be statically analyzed.</summary>
    public const string IL2062 = "IL2062";

    /// <summary>The return value of method has a DynamicallyAccessedMembersAttribute, but the value returned from the method can not be statically analyzed.</summary>
    public const string IL2063 = "IL2063";

    /// <summary>The field has a DynamicallyAccessedMembersAttribute, but the value assigned to it can not be statically analyzed.</summary>
    public const string IL2064 = "IL2064";

    /// <summary>The method has a DynamicallyAccessedMembersAttribute (which applies to the implicit 'this' parameter), but the value used for the 'this' parameter can not be statically analyzed.</summary>
    public const string IL2065 = "IL2065";

    /// <summary>The generic parameter of type or method has a DynamicallyAccessedMembersAttribute, but the value used for it can not be statically analyzed.</summary>
    public const string IL2066 = "IL2066";

    /// <summary>Target parameter argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The parameter of method does not have matching annotations.</summary>
    public const string IL2067 = "IL2067";

    /// <summary>Target method return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The parameter of method does not have matching annotations.</summary>
    public const string IL2068 = "IL2068";

    /// <summary>Value stored in field does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The parameter of method does not have matching annotations.</summary>
    public const string IL2069 = "IL2069";

    /// <summary>'this' argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The parameter of method does not have matching annotations.</summary>
    public const string IL2070 = "IL2070";

    /// <summary>Generic argument does not satisfy 'DynamicallyAccessedMembersAttribute' in target method or type. The parameter of method does not have matching annotations.</summary>
    public const string IL2071 = "IL2071";

    /// <summary>Target parameter argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The return value of the source method does not have matching annotations.</summary>
    public const string IL2072 = "IL2072";

    /// <summary>Target method return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The return value of the source method does not have matching annotations.</summary>
    public const string IL2073 = "IL2073";

    /// <summary>Value stored in field does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The return value of the source method does not have matching annotations.</summary>
    public const string IL2074 = "IL2074";

    /// <summary>'this' argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The return value of the source method does not have matching annotations.</summary>
    public const string IL2075 = "IL2075";

    /// <summary>Target generic argument does not satisfy 'DynamicallyAccessedMembersAttribute' in target method or type. The return value of the source method does not have matching annotations. The source value must declare at least the same requirements as those declared on the target location it is assigned to.</summary>
    public const string IL2076 = "IL2076";

    /// <summary>Target parameter argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The source field does not have matching annotations.</summary>
    public const string IL2077 = "IL2077";

    /// <summary>Target method return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The source field does not have matching annotations.</summary>
    public const string IL2078 = "IL2078";

    /// <summary>Value stored in target field does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The source field does not have matching annotations.</summary>
    public const string IL2079 = "IL2079";

    /// <summary>'this' argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The source field does not have matching annotations.</summary>
    public const string IL2080 = "IL2080";

    /// <summary>Target generic argument does not satisfy 'DynamicallyAccessedMembersAttribute' in target method or type. The source field does not have matching annotations.</summary>
    public const string IL2081 = "IL2081";

    /// <summary>Target parameter argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The implicit 'this' argument of source method does not have matching annotations.</summary>
    public const string IL2082 = "IL2082";

    /// <summary>Target method return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The implicit 'this' argument of source method does not have matching annotations.</summary>
    public const string IL2083 = "IL2083";

    /// <summary>Value stored in target field does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The implicit 'this' argument of source method does not have matching annotations.</summary>
    public const string IL2084 = "IL2084";

    /// <summary>'this' argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The implicit 'this' argument of source method does not have matching annotations.</summary>
    public const string IL2085 = "IL2085";

    /// <summary>Target generic argument does not satisfy 'DynamicallyAccessedMembersAttribute' in target method or type. The implicit 'this' argument of source method does not have matching annotations.</summary>
    public const string IL2086 = "IL2086";

    /// <summary>Target parameter argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The generic parameter of the source method or type does not have matching annotations.</summary>
    public const string IL2087 = "IL2087";

    /// <summary>Target method return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The generic parameter of the source method or type does not have matching annotations.</summary>
    public const string IL2088 = "IL2088";

    /// <summary>Value stored in target field does not satisfy 'DynamicallyAccessedMembersAttribute' requirements. The generic parameter of the source method or type does not have matching annotations.</summary>
    public const string IL2089 = "IL2089";

    /// <summary>'this' argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to target method. The generic parameter of the source method or type does not have matching annotations.</summary>
    public const string IL2090 = "IL2090";

    /// <summary>Target generic argument does not satisfy 'DynamicallyAccessedMembersAttribute' in target method or type. The generic parameter of the source method or type does not have matching annotations.</summary>
    public const string IL2091 = "IL2091";

    /// <summary>'DynamicallyAccessedMemberTypes' on the parameter of method don't match overridden parameter of method. All overridden members must have the same 'DynamicallyAccessedMembersAttribute' usage.</summary>
    public const string IL2092 = "IL2092";

    /// <summary>'DynamicallyAccessedMemberTypes' on the return value of method don't match overridden return value of method. All overridden members must have the same 'DynamicallyAccessedMembersAttribute' usage.</summary>
    public const string IL2093 = "IL2093";

    /// <summary>'DynamicallyAccessedMemberTypes' on the implicit 'this' parameter of method don't match overridden implicit 'this' parameter of method. All overridden members must have the same 'DynamicallyAccessedMembersAttribute' usage.</summary>
    public const string IL2094 = "IL2094";

    /// <summary>'DynamicallyAccessedMemberTypes' on the generic parameter of method or type don't match overridden generic parameter method or type. All overridden members must have the same 'DynamicallyAccessedMembersAttribute' usage.</summary>
    public const string IL2095 = "IL2095";

    /// <summary>Call to 'Type.GetType' method can perform case insensitive lookup of the type, currently trimming can not guarantee presence of all the matching types.</summary>
    public const string IL2096 = "IL2096";

    /// <summary>Field has 'DynamicallyAccessedMembersAttribute', but that attribute can only be applied to fields of type 'System.Type' or 'System.String'.</summary>
    public const string IL2097 = "IL2097";

    /// <summary>Parameter of method has 'DynamicallyAccessedMembersAttribute', but that attribute can only be applied to parameters of type 'System.Type' or 'System.String'.</summary>
    public const string IL2098 = "IL2098";

    /// <summary>Property has 'DynamicallyAccessedMembersAttribute', but that attribute can only be applied to properties of type 'System.Type' or 'System.String'.</summary>
    public const string IL2099 = "IL2099";

    /// <summary>Value passed to the parameter of method cannot be statically determined as a property accessor.</summary>
    public const string IL2103 = "IL2103";

    /// <summary>Return type of method has 'DynamicallyAccessedMembersAttribute', but that attribute can only be applied to properties of type 'System.Type' or 'System.String'.</summary>
    public const string IL2106 = "IL2106";

    /// <summary>Field with 'DynamicallyAccessedMembersAttribute' is accessed via reflection. Trimmer can't guarantee availability of the requirements of the field.</summary>
    public const string IL2110 = "IL2110";

    /// <summary>Method with parameters or return value with DynamicallyAccessedMembersAttribute is accessed via reflection. Trimmer can't guarantee availability of the requirements of the method.</summary>
    public const string IL2111 = "IL2111";

    /// <summary>'DynamicallyAccessedMembersAttribute' on a type or one of its base types references a member which requires unreferenced code.</summary>
    public const string IL2112 = "IL2112";

    /// <summary>'DynamicallyAccessedMembersAttribute' on a type or one of its base types references a member which requires unreferenced code.</summary>
    public const string IL2113 = "IL2113";

    /// <summary>'DynamicallyAccessedMembersAttribute' on a type or one of its base types references a member which has 'DynamicallyAccessedMembersAttribute' requirements.</summary>
    public const string IL2114 = "IL2114";

    /// <summary>'DynamicallyAccessedMembersAttribute' on a type or one of its base types references a member which has 'DynamicallyAccessedMembersAttribute' requirements.</summary>
    public const string IL2115 = "IL2115";

    /// <summary>The use of 'RequiresUnreferencedCodeAttribute' on static constructors is disallowed since is a method not callable by the user, is only called by the runtime. Placing the attribute directly on the static constructor will have no effect, instead use 'RequiresUnreferencedCodeAttribute' on the type which will handle warning and silencing from the static constructor.</summary>
    public const string IL2116 = "IL2116";

    /// <summary>Type name is not assembly qualified.</summary>
    public const string IL2122 = "IL2122";

    /// <summary>The use of 'RequiresUnreferencedCodeAttribute' on entry points is disallowed since the method will be called from outside the visible app.</summary>
    public const string IL2123 = "IL2123";

    /// <summary>The provided generic argument cannot be statically determined.</summary>
    public const string IL2124 = "IL2124";

    /// <summary>Referenced assembly is not marked as trimmable.</summary>
    public const string IL2125 = "IL2125";

    /// <summary>Trim dataflow analysis took too long to complete. Trim safety cannot be guaranteed.</summary>
    public const string IL2126 = "IL2126";

    /// <summary>'DynamicallyAccessedMembersAttribute' on extension property is ignored.</summary>
    public const string IL2127 = "IL2127";

    /// <summary>Avoid accessing Assembly file path when publishing as a single file.</summary>
    public const string IL3000 = "IL3000";

    /// <summary>Avoid accessing Assembly file path when publishing as a single file.</summary>
    public const string IL3001 = "IL3001";

    /// <summary>Avoid calling members marked with 'RequiresAssemblyFilesAttribute' when publishing as a single-file.</summary>
    public const string IL3002 = "IL3002";

    /// <summary>'RequiresAssemblyFilesAttribute' annotations must match across all interface implementations or overrides.</summary>
    public const string IL3003 = "IL3003";

    /// <summary>'RequiresAssemblyFilesAttribute' cannot be used on static constructors because they are not directly callable. Consider placing the attribute on the type instead.</summary>
    public const string IL3004 = "IL3004";

    /// <summary>The use of 'RequiresAssemblyFilesAttribute' on entry points is disallowed since the method will be called from outside the visible app.</summary>
    public const string IL3005 = "IL3005";

    /// <summary>Calling members annotated with 'RequiresDynamicCodeAttribute' may break functionality when AOT compiling.</summary>
    public const string IL3050 = "IL3050";

    /// <summary>'RequiresDynamicCodeAttribute' annotations must match across all interface implementations or overrides.</summary>
    public const string IL3051 = "IL3051";

    /// <summary>'RequiresDynamicCodeAttribute' cannot be used on static constructors because they are not directly callable. Consider placing the attribute on the type instead.</summary>
    public const string IL3056 = "IL3056";

    /// <summary>The use of 'RequiresDynamicCodeAttribute' on entry points is disallowed since the method will be called from outside the visible app.</summary>
    public const string IL3057 = "IL3057";

    /// <summary>Referenced assembly is not marked as AOT-compatible.</summary>
    public const string IL3058 = "IL3058";

    /// <summary>Return value does not match FeatureGuard annotations of the property. The check should return false whenever any of the features referenced in the FeatureGuard annotations is disabled.</summary>
    public const string IL4000 = "IL4000";

    /// <summary>Invalid FeatureGuardAttribute.</summary>
    public const string IL4001 = "IL4001";

    /// <summary>Add public types and members to the declared API.</summary>
    public const string RS0016 = "RS0016";

    /// <summary>Remove deleted types and members from the declared API.</summary>
    public const string RS0017 = "RS0017";

    /// <summary>Constructor make noninheritable base class inheritable.</summary>
    public const string RS0022 = "RS0022";

    /// <summary>The contents of the public API files are invalid.</summary>
    public const string RS0024 = "RS0024";

    /// <summary>Do not duplicate symbols in public API files.</summary>
    public const string RS0025 = "RS0025";

    /// <summary>Do not add multiple public overloads with optional parameters.</summary>
    public const string RS0026 = "RS0026";

    /// <summary>API with optional parameter(s) should have the most parameters amongst its public overloads.</summary>
    public const string RS0027 = "RS0027";

    /// <summary>Annotate nullability of public types and members in the declared API.</summary>
    public const string RS0036 = "RS0036";

    /// <summary>Enable tracking of nullability of reference types in the declared API.</summary>
    public const string RS0037 = "RS0037";

    /// <summary>Public members should not use oblivious types.</summary>
    public const string RS0041 = "RS0041";

    /// <summary>Missing shipped or unshipped public API file.</summary>
    public const string RS0048 = "RS0048";

    /// <summary>API is marked as removed but it exists in source code.</summary>
    public const string RS0050 = "RS0050";

    /// <summary>Add internal types and members to the declared API.</summary>
    public const string RS0051 = "RS0051";

    /// <summary>Remove deleted types and members from the declared internal API.</summary>
    public const string RS0052 = "RS0052";

    /// <summary>The contents of the internal API files are invalid.</summary>
    public const string RS0053 = "RS0053";

    /// <summary>Do not duplicate symbols in internal API files.</summary>
    public const string RS0054 = "RS0054";

    /// <summary>Annotate nullability of internal types and members in the declared API.</summary>
    public const string RS0055 = "RS0055";

    /// <summary>Enable tracking of nullability of reference types in the declared API.</summary>
    public const string RS0056 = "RS0056";

    /// <summary>Internal members should not use oblivious types.</summary>
    public const string RS0057 = "RS0057";

    /// <summary>Missing shipped or unshipped internal API file.</summary>
    public const string RS0058 = "RS0058";

    /// <summary>Do not add multiple public overloads with optional parameters.</summary>
    public const string RS0059 = "RS0059";

    /// <summary>API with optional parameter(s) should have the most parameters amongst its public overloads.</summary>
    public const string RS0060 = "RS0060";

    /// <summary>Constructor make noninheritable base class inheritable.</summary>
    public const string RS0061 = "RS0061";

    /// <summary>Aspire container images should pin tag and digest together without committed placeholder digests.</summary>
    public const string SKASPIRE001 = "SKASPIRE001";

    /// <summary>Annotate intentional runtime endpoint binding.</summary>
    public const string SKASPNET001 = "SKASPNET001";

    /// <summary>Services should not call other catalogued services over ordinary HTTP; not configurable; requires ServiceBoundaries.txt.</summary>
    public const string SKASPNET002 = "SKASPNET002";

    /// <summary>Service-boundary catalog must be valid and unambiguous; not configurable.</summary>
    public const string SKASPNET003 = "SKASPNET003";

    /// <summary>A component flag is set before an await and reset without try/finally.</summary>
    public const string SKBLZ001 = "SKBLZ001";

    /// <summary>A component injects a service that goes stale in a long-lived circuit scope.</summary>
    public const string SKBLZ002 = "SKBLZ002";

    /// <summary>A component loop renders rows, list items or components without a key.</summary>
    public const string SKBLZ003 = "SKBLZ003";

    /// <summary>A routable component reads a parameter in OnInitialized, which does not run again when the route changes it.</summary>
    public const string SKBLZ004 = "SKBLZ004";

    /// <summary>A tool sends an HTTP request itself instead of calling a client in a library.</summary>
    public const string SKCLI001 = "SKCLI001";

    /// <summary>A tool executable declares a type besides the type of its entry point.</summary>
    public const string SKCLI002 = "SKCLI002";

    /// <summary>Domain-model properties should not expose non-private setters.</summary>
    public const string SKDOM001 = "SKDOM001";

    /// <summary>Domain-model properties should not expose mutable collections outside their assembly.</summary>
    public const string SKDOM002 = "SKDOM002";

    /// <summary>Domain code should not read the ambient clock (DateTime.Now, UtcNow, Today, DateTimeOffset.Now, UtcNow, Guid.CreateVersion7()).</summary>
    public const string SKDOM003 = "SKDOM003";

    /// <summary>Top-level static classes whose public methods all return Result or Result&lt;T&gt; should end with Errors.</summary>
    public const string SKDOM004 = "SKDOM004";

    /// <summary>A unique index is not tagged with an application rule through HasUniqueRule.</summary>
    public const string SKEF001 = "SKEF001";

    /// <summary>Request or upload streams should not be buffered into memory without an explicit length bound.</summary>
    public const string SKIO001 = "SKIO001";

    /// <summary>Hand-rolled stream copy loops into a MemoryStream should use SeekableContent or enforce a length bound.</summary>
    public const string SKIO002 = "SKIO002";

    /// <summary>Upload and raw-body endpoints should set a request size limit; enable warning severity where the host does not enforce one.</summary>
    public const string SKIO003 = "SKIO003";

    /// <summary>Identity generation requires a partial class.</summary>
    public const string SKMDL001 = "SKMDL001";

    /// <summary>Identity generation requires IIdentified&lt;TId&gt;.</summary>
    public const string SKMDL002 = "SKMDL002";

    /// <summary>Identity generation requires a readable Id property.</summary>
    public const string SKMDL003 = "SKMDL003";

    /// <summary>Identity generation requires matching Id type.</summary>
    public const string SKMDL004 = "SKMDL004";

    /// <summary>Identity generation does not support inherited models.</summary>
    public const string SKMDL005 = "SKMDL005";

    /// <summary>Identity generation does not support nested models.</summary>
    public const string SKMDL006 = "SKMDL006";

    /// <summary>Identity generation requires a stable Id property.</summary>
    public const string SKMDL007 = "SKMDL007";

    /// <summary>Identity generation supports class declarations only.</summary>
    public const string SKMDL008 = "SKMDL008";

    /// <summary>Identity generation does not support generic models.</summary>
    public const string SKMDL009 = "SKMDL009";

    /// <summary>Value-object generation requires an underlying type.</summary>
    public const string SKMDL010 = "SKMDL010";

    /// <summary>Value-object generation supports readonly record structs only.</summary>
    public const string SKMDL011 = "SKMDL011";

    /// <summary>Value-object generation requires a partial declaration.</summary>
    public const string SKMDL012 = "SKMDL012";

    /// <summary>Value-object generation does not support nested types.</summary>
    public const string SKMDL013 = "SKMDL013";

    /// <summary>Value-object generation does not support generic types.</summary>
    public const string SKMDL014 = "SKMDL014";

    /// <summary>Value-object generation requires a supported scalar type.</summary>
    public const string SKMDL015 = "SKMDL015";

    /// <summary>JSON value-object generation requires System.Text.Json.</summary>
    public const string SKMDL016 = "SKMDL016";

    /// <summary>EF Core value-object generation requires Microsoft.EntityFrameworkCore.</summary>
    public const string SKMDL017 = "SKMDL017";

    /// <summary>Value-object template does not support the selected underlying type.</summary>
    public const string SKMDL018 = "SKMDL018";

    /// <summary>Value-object generation does not support explicit constructors.</summary>
    public const string SKMDL019 = "SKMDL019";

    /// <summary>Value-object generation requires generated member names to be unused.</summary>
    public const string SKMDL020 = "SKMDL020";

    /// <summary>Value-object generation requires one attribute configuration per type.</summary>
    public const string SKMDL021 = "SKMDL021";

    /// <summary>Identity generation conflicts with a declared equality member.</summary>
    public const string SKMDL022 = "SKMDL022";

    /// <summary>Request has no handler.</summary>
    public const string SKMED001 = "SKMED001";

    /// <summary>Request has multiple handlers.</summary>
    public const string SKMED002 = "SKMED002";

    /// <summary>Handler has invalid signature.</summary>
    public const string SKMED003 = "SKMED003";

    /// <summary>Handler is missing CancellationToken ct.</summary>
    public const string SKMED004 = "SKMED004";

    /// <summary>Handler return type does not match request response type.</summary>
    public const string SKMED005 = "SKMED005";

    /// <summary>Mediator call does not pass available CancellationToken ct.</summary>
    public const string SKMED006 = "SKMED006";

    /// <summary>Async stream Handle method is missing [EnumeratorCancellation].</summary>
    public const string SKMED007 = "SKMED007";

    /// <summary>CancellationToken parameter has no effect in non-iterator stream handler.</summary>
    public const string SKMED008 = "SKMED008";

    /// <summary>Mediator registration type is inaccessible.</summary>
    public const string SKMED010 = "SKMED010";

    /// <summary>Handler module is not marked with [assembly: MediatorModule].</summary>
    public const string SKMED011 = "SKMED011";

    /// <summary>Generated mediator registration is duplicated.</summary>
    public const string SKMED012 = "SKMED012";

    /// <summary>Generated object dispatch coverage cannot be proven.</summary>
    public const string SKMED013 = "SKMED013";

    /// <summary>Pipeline behavior has invalid generic arity.</summary>
    public const string SKMED020 = "SKMED020";

    /// <summary>Duplicate pipeline order.</summary>
    public const string SKMED021 = "SKMED021";

    /// <summary>Pipeline behavior is registered but never applies.</summary>
    public const string SKMED022 = "SKMED022";

    /// <summary>Pipeline behavior constraints cannot bind to any request.</summary>
    public const string SKMED023 = "SKMED023";

    /// <summary>Notification handlers require explicit order.</summary>
    public const string SKMED200 = "SKMED200";

    /// <summary>Duplicate notification handler order.</summary>
    public const string SKMED201 = "SKMED201";

    /// <summary>Handler should not call mediator send APIs directly.</summary>
    public const string SKMED500 = "SKMED500";

    /// <summary>Registered integration-event consumer has no concrete handler.</summary>
    public const string SKMSG001 = "SKMSG001";

    /// <summary>Registered integration-event consumer has multiple concrete handlers.</summary>
    public const string SKMSG002 = "SKMSG002";

    /// <summary>Statically known integration-event consumers declare the same event type.</summary>
    public const string SKMSG003 = "SKMSG003";

    /// <summary>Integration-event mapping method or containing type is invalid for generated dispatch.</summary>
    public const string SKMSG004 = "SKMSG004";

    /// <summary>Multiple mapping methods declare the same domain-event and integration-event pair.</summary>
    public const string SKMSG005 = "SKMSG005";

    /// <summary>Registered integration-event contract must be concrete, closed, and accessible to generated code; a Protobuf consumer must also implement Google.Protobuf.IMessage and have a public parameterless constructor.</summary>
    public const string SKMSG006 = "SKMSG006";

    /// <summary>CallProxy can only wrap an interface.</summary>
    public const string SKPRX001 = "SKPRX001";

    /// <summary>CallProxy needs an interface the test assembly can implement.</summary>
    public const string SKPRX002 = "SKPRX002";

    /// <summary>CallProxy supports interface methods without ref, out or in parameters only.</summary>
    public const string SKPRX003 = "SKPRX003";

    /// <summary>CallProxy typed hooks need C# 14.</summary>
    public const string SKPRX004 = "SKPRX004";

    /// <summary>Minimal API endpoint delegates should not return Result or Result&lt;T&gt; directly.</summary>
    public const string SKRES001 = "SKRES001";

    /// <summary>The Result returned by a call should not be discarded.</summary>
    public const string SKRES002 = "SKRES002";

    /// <summary>Method name should not end with Async unless an inherited contract requires it.</summary>
    public const string SKSTYLE001 = "SKSTYLE001";

    /// <summary>CancellationToken parameters should be named ct.</summary>
    public const string SKSTYLE002 = "SKSTYLE002";

    /// <summary>CancellationToken parameters should not declare default values.</summary>
    public const string SKSTYLE003 = "SKSTYLE003";

    /// <summary>Source files should not declare more than one top-level type.</summary>
    public const string SKSTYLE004 = "SKSTYLE004";

    /// <summary>Generic type names should not include suffixes that repeat generic arity.</summary>
    public const string SKSTYLE005 = "SKSTYLE005";

    /// <summary>Catch filters should not suppress every OperationCanceledException without checking the operation token.</summary>
    public const string SKSTYLE006 = "SKSTYLE006";

    /// <summary>Production logging should use source-generated LoggerMessage methods.</summary>
    public const string SKSTYLE007 = "SKSTYLE007";

    /// <summary>Domain event types implementing IDomainEvent should end with DomainEvent.</summary>
    public const string SKSTYLE008 = "SKSTYLE008";

    /// <summary>Result-returning methods should be able to return a failure Result.</summary>
    public const string SKSTYLE009 = "SKSTYLE009";

    /// <summary>Result-returning methods should use Option for not-found outcomes.</summary>
    public const string SKSTYLE010 = "SKSTYLE010";

    /// <summary>Review whole-input reads in size-sensitive code; enable warning severity for selected production scopes.</summary>
    public const string SKSTYLE011 = "SKSTYLE011";

    /// <summary>Replace registered direct C# string literals with their canonical constant.</summary>
    public const string SKSTYLE012 = "SKSTYLE012";

    /// <summary>Governed literal catalog must be valid and unambiguous.</summary>
    public const string SKSTYLE013 = "SKSTYLE013";

    /// <summary>Use TimeProvider for current time.</summary>
    public const string SKSTYLE014 = "SKSTYLE014";

    /// <summary>Require case-insensitive property names on API JSON contexts; enable for API payload scopes.</summary>
    public const string SKSTYLE015 = "SKSTYLE015";

    /// <summary>File name should match its single top-level type.</summary>
    public const string SKSTYLE016 = "SKSTYLE016";

    /// <summary>Internal types and members, which CS1591 does not cover, should have XML documentation.</summary>
    public const string SKSTYLE017 = "SKSTYLE017";

    /// <summary>Documented members should list each exception they throw in an exception tag.</summary>
    public const string SKSTYLE018 = "SKSTYLE018";

    /// <summary>An initialized Result can use Map for a guarded success projection.</summary>
    public const string SKSTYLE019 = "SKSTYLE019";

    /// <summary>Review routines exceeding a configurable nesting-weighted complexity threshold.</summary>
    public const string SKSTYLE020 = "SKSTYLE020";

    /// <summary>Functions returning a task from another call should be async and await it.</summary>
    public const string SKSTYLE021 = "SKSTYLE021";

    /// <summary>Integration event types implementing IIntegrationEvent should end with IntegrationEvent; enable warning severity where event names are repository-owned.</summary>
    public const string SKSTYLE022 = "SKSTYLE022";

    /// <summary>Empty catch blocks should contain a comment that explains why the exception is ignored.</summary>
    public const string SKSTYLE023 = "SKSTYLE023";

    /// <summary>SuppressMessage attributes should state a real justification.</summary>
    public const string SKSTYLE024 = "SKSTYLE024";

    /// <summary>pragma warning disable directives should carry a trailing justification comment.</summary>
    public const string SKSTYLE025 = "SKSTYLE025";

    /// <summary>pragma warning disable directives inside code should be restored in the same file.</summary>
    public const string SKSTYLE026 = "SKSTYLE026";

    /// <summary>Avoid the dynamic type.</summary>
    public const string SKSTYLE027 = "SKSTYLE027";

    /// <summary>Production code should drive Task.Delay and Thread.Sleep waits through TimeProvider.</summary>
    public const string SKSTYLE028 = "SKSTYLE028";

    /// <summary>RuleExemption attributes should name the rule and state a real reason.</summary>
    public const string SKSTYLE029 = "SKSTYLE029";

    /// <summary>InternalsVisibleTo should name only test assemblies.</summary>
    public const string SKSTYLE030 = "SKSTYLE030";

    /// <summary>Comments inside bodies restate code; name the code, or start the comment with WHY: or WORKAROUND: and the reason.</summary>
    public const string SKSTYLE031 = "SKSTYLE031";

    /// <summary>Members of types hidden from other assemblies should be public rather than internal.</summary>
    public const string SKSTYLE032 = "SKSTYLE032";

    /// <summary>Suppressions and exemptions should name rules and categories through constants.</summary>
    public const string SKSTYLE033 = "SKSTYLE033";

    /// <summary>A justification that several suppressions repeat should be one constant.</summary>
    public const string SKSTYLE034 = "SKSTYLE034";

    /// <summary>Member access on a parenthesized await should use a named variable.</summary>
    public const string SKSTYLE035 = "SKSTYLE035";

    /// <summary>Production code should await a task instead of blocking on Wait, Result or GetAwaiter().GetResult().</summary>
    public const string SKSTYLE036 = "SKSTYLE036";

    /// <summary>Production code should not decide on the text of an exception message.</summary>
    public const string SKSTYLE037 = "SKSTYLE037";

    /// <summary>xUnit test methods should not use pragma warning suppressions.</summary>
    public const string SKTEST001 = "SKTEST001";

    /// <summary>xUnit test methods should follow the underscore naming convention.</summary>
    public const string SKTEST002 = "SKTEST002";

    /// <summary>xUnit test methods should include configured required trait metadata.</summary>
    public const string SKTEST003 = "SKTEST003";

    /// <summary>xUnit tests should keep helper methods, nested helper types, and local helper functions out of test classes and test methods.</summary>
    public const string SKTEST004 = "SKTEST004";

    /// <summary>Serial xUnit collection definitions should declare a justification.</summary>
    public const string SKTEST005 = "SKTEST005";

    /// <summary>Test code should use repository assertion wrappers instead of direct xUnit assertions.</summary>
    public const string SKTEST006 = "SKTEST006";

    /// <summary>Complete explicit Arrange/Act/Assert marker sets in xUnit test methods should stay ordered.</summary>
    public const string SKTEST007 = "SKTEST007";

    /// <summary>xUnit test methods should not use manual try/catch/finally control flow.</summary>
    public const string SKTEST008 = "SKTEST008";

    /// <summary>xUnit trait metadata should use canonical constants when they exist.</summary>
    public const string SKTEST009 = "SKTEST009";

    /// <summary>Test activity listeners should filter by source identity.</summary>
    public const string SKTEST010 = "SKTEST010";

    /// <summary>Inline adjacent one-use assertion lambdas only when overload binding is preserved.</summary>
    public const string SKTEST011 = "SKTEST011";

    /// <summary>Use ShouldHaveSingleItem for assertion-like LINQ Single calls.</summary>
    public const string SKTEST012 = "SKTEST012";

    /// <summary>Use semantic assertions or named assertion targets instead of parenthesized receivers.</summary>
    public const string SKTEST013 = "SKTEST013";

    /// <summary>Prevent conditional access from skipping ShouldBe assertions.</summary>
    public const string SKTEST014 = "SKTEST014";

    /// <summary>Use ShouldHaveTitle for supported Playwright title assertions.</summary>
    public const string SKTEST015 = "SKTEST015";

    /// <summary>Construct the system under test in Arrange.</summary>
    public const string SKTEST016 = "SKTEST016";

    /// <summary>Public assertions should have a userMessage overload; enable warning severity in assertion libraries.</summary>
    public const string SKTEST017 = "SKTEST017";

    /// <summary>xUnit test methods should declare exactly one valid test scope.</summary>
    public const string SKTEST018 = "SKTEST018";

    /// <summary>Wait for a page address with ExpectPath, not WaitForURLAsync.</summary>
    public const string SKTEST020 = "SKTEST020";

    /// <summary>Configured test method name segments must be new letter-and-digit words.</summary>
    public const string SKTEST021 = "SKTEST021";

    /// <summary>Capture test output with InvariantStringWriter or an explicit NewLine, not the platform line ending.</summary>
    public const string SKTEST022 = "SKTEST022";

    /// <summary>Move direct test-body dependency injection operations to a typed fixture in suites that opt in.</summary>
    public const string SKTEST023 = "SKTEST023";

    /// <summary>Wait for observable browser conditions instead of fixed Playwright page and frame delays in suites that opt in.</summary>
    public const string SKTEST024 = "SKTEST024";

    /// <summary>Skip a test or data row only under a SkipUnless or SkipWhen condition.</summary>
    public const string SKTEST025 = "SKTEST025";

    /// <summary>Wait for a condition instead of a fixed Thread.Sleep or Task.Delay in test code.</summary>
    public const string SKTEST026 = "SKTEST026";

    /// <summary>xUnit test methods should mark their Act phase.</summary>
    public const string SKTEST027 = "SKTEST027";

    /// <summary>Test code should set an environment variable only where it is restored: in a disposable type or before a finally block that sets it again.</summary>
    public const string SKTEST028 = "SKTEST028";

    /// <summary>Do not share a key or hash object between threads.</summary>
    public const string SKTEST029 = "SKTEST029";
}
