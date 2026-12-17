using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class MsiApiFake : IMsiApi
        {
            internal const string Code = "{ABCDEF01-1234-1234-1234-123456789012}";
            internal uint[] Contexts = { 4 };
            internal uint End = 259, Error, Observed;
            internal int Overall = 5, Calls;
            internal string Value = "5";

            public uint Enumerate(uint index, out string product, out uint context)
            {
                Calls++;
                product = Code;
                context = index < Contexts.Length ? Contexts[index] : 0;
                return index < Contexts.Length ? 0 : End;
            }

            public int State(string product) { return product == Code ? Overall : -2; }

            public uint Info(string product, uint context, out string state)
            {
                Observed = context;
                state = Value;
                return product == Code ? Error : 87;
            }
        }

        private static void TestMsiQuery(List<string> results)
        {
            Action<MsiApiFake,RegistryHive,MsiProductState,string> expect = (api, hive, expected, name) =>
            {
                IMsiProductQuery query = new WindowsMsiProductQuery(api);
                var target = new ApplicationIdentity(hive, RegistryView.Registry32, MsiApiFake.Code, new Guid(MsiApiFake.Code));
                var actual = query.Query(target);
                bool ok = api.Calls > 0 && actual == expected &&
                    (expected != MsiProductState.Installed || api.Observed == api.Contexts[0]);
                results.Add((ok ? "PASS" : "FAIL") + " | MSI query | " + name);
            };
            var machine = RegistryHive.LocalMachine;
            var user = RegistryHive.CurrentUser;
            expect(new MsiApiFake(), machine, MsiProductState.Installed, "machine");
            expect(new MsiApiFake { Contexts = new uint[] { 1 } }, user, MsiProductState.Installed, "managed user");
            expect(new MsiApiFake { Contexts = new uint[] { 2 } }, user, MsiProductState.Installed, "unmanaged user");
            expect(new MsiApiFake(), user, MsiProductState.Ambiguous, "wrong hive");
            expect(new MsiApiFake { Contexts = new uint[] { 2, 4 } }, machine, MsiProductState.Ambiguous, "multiple contexts");
            expect(new MsiApiFake { Contexts = new uint[0] }, user, MsiProductState.Absent, "complete enumeration empty");
            expect(new MsiApiFake { Value = "1", Overall = 1 }, machine, MsiProductState.Advertised, "advertised");
            expect(new MsiApiFake { Value = "1" }, machine, MsiProductState.Ambiguous, "conflicting states");
            expect(new MsiApiFake { End = 5 }, machine, MsiProductState.AccessDenied, "enumeration denied");
            expect(new MsiApiFake { Error = 5 }, machine, MsiProductState.AccessDenied, "info denied");
            expect(new MsiApiFake { Overall = -1 }, machine, MsiProductState.Unknown, "unknown is not absent");
            expect(new MsiApiFake { Overall = 2 }, machine, MsiProductState.Unknown, "other user is not absent");
            expect(new MsiApiFake { Error = 1605 }, machine, MsiProductState.Unknown, "product vanished");
            expect(new MsiApiFake { Error = 9999 }, machine, MsiProductState.Unknown, "unknown error");
            expect(new MsiApiFake { End = 9999, Contexts = new uint[0] }, machine, MsiProductState.Unknown, "incomplete enumeration");
        }
    }
}
