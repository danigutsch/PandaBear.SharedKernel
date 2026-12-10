namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Lists the observations that must never produce a plan.</summary>
internal static class PoolPlanRefusals
{
    /// <summary>The baseline kind, the diagnostic fragment and the edits that cause the refusal.</summary>
    internal static TheoryData<string, string, string[]> Cases()
    {
        var cases = new TheoryData<string, string, string[]>();
        Document(cases);
        Declaration(cases);
        Disks(cases);
        Elsewhere(cases);
        Imported(cases);
        Exported(cases);
        return cases;
    }

    private static void Add(TheoryData<string, string, string[]> cases, string kind, string message, params string[] edits) => cases.Add(kind, message, edits);

    private static void Document(TheoryData<string, string, string[]> cases)
    {
        Add(cases, "create", "unknown name 'x'", "x=1");
        Add(cases, "create", "unknown name 'state'", """pool/state="present" """);
        Add(cases, "create", "must declare version 1", "version=2");
        Add(cases, "create", "lacks 'pools'", "pools=");
        Add(cases, "create", "lacks 'importable'", "importable=");
        Add(cases, "create", "lacks 'disks'", "disks=");
        Add(cases, "create", "'pools' must be a list", "pools={}");
        Add(cases, "create", "must be text", """pool/name="" """);
        Add(cases, "create", "unsigned decimal integer", """pool/guid="abc" """);
        Add(cases, "create", "unsigned decimal integer", "pool/guid=-4");
        Add(cases, "create", "unsigned decimal integer", "pool/guid=1.5");
        Add(cases, "create", "without the 'guid'", "pool/recreate=true");
        Add(cases, "create", "must be true or false", "pool/guid=7", """pool/recreate="yes" """);
    }

    private static void Declaration(TheoryData<string, string, string[]> cases)
    {
        Add(cases, "create", "not supported in the 'data' class", """pool/topology/data/0/type="draid" """);
        Add(cases, "create", "not supported in the 'data' class", """pool/topology/data/0/type="MIRROR" """);
        Add(cases, "create", "not supported in the 'cache' class", """pool/topology/cache=[{"type":"mirror","disks":[{"id":"bay-c","serial":"serial-c"},{"id":"bay-b","serial":"serial-b"}]}]""");
        Add(cases, "create", "unknown name 'spare'", "pool/topology/spare=[]");
        Add(cases, "create", "appears more than once", """pool/topology/data/0/disks/2={"id":"bay-a","serial":"serial-a"}""");
        Add(cases, "create", "appears more than once", """pool/topology/log=[{"type":"stripe","disks":[{"id":"bay-a","serial":"serial-a"}]}]""");
        Add(cases, "create", "cannot have 1 disks", "pool/topology/data/0/disks/1=");
        Add(cases, "create", "cannot have 2 disks", """pool/topology/data/0/type="stripe" """);
        Add(cases, "create", "cannot have 2 disks", """pool/topology/data/0/type="raidz2" """);
        Add(cases, "create", "cannot have 3 disks", """pool/topology/data/0/type="raidz3" """, """pool/topology/data/0/disks/2={"id":"bay-c","serial":"serial-c"}""");
        Add(cases, "create", "at least one 'data' vdev", "pool/topology/data=[]");
        Add(cases, "create", "lacks 'data'", "pool/topology/data=");
        Add(cases, "create", "lacks 'serial'", "pool/topology/data/0/disks/0/serial=");
        Add(cases, "create", "unknown name 'wipe'", "pool/topology/data/0/disks/0/wipe=true");
        Add(cases, "create", "invalid device name", """pool/topology/data/0/disks/0/device="a/b" """);
        Add(cases, "create", "must be a mapping", "pool/topology/data/0=1");
    }

    private static void Disks(TheoryData<string, string, string[]> cases)
    {
        Add(cases, "create", "was not observed", """pool/topology/data/0/disks/0/id="bay-x" """);
        Add(cases, "create", "expects another serial", """pool/topology/data/0/disks/0/serial="replacement" """);
        Add(cases, "create", "expects another model", """pool/topology/data/0/disks/0/model="huge" """);
        Add(cases, "create", "expects another device", """pool/topology/data/0/disks/0/device="sdq" """);
        Add(cases, "create", "expects another subsystem", """pool/topology/data/0/disks/0/subsystem="nvme" """);
        Add(cases, "create", "same disk identifier more than once", """disks/1/id="bay-a" """);
        Add(cases, "create", "same disk device more than once", """disks/1/device="/dev/sda" """);
        Add(cases, "create", "holds system data", "disks/0/system=true");
        Add(cases, "create", "belongs to the pool 'other'", """disks/0/pool="other" """);
        Add(cases, "create", "carries a pool label", """disks/0/pool="archive" """);
        Add(cases, "create", "lacks 'pool'", "disks/0/pool=");
        Add(cases, "create", "lacks 'system'", "disks/0/system=");
        Add(cases, "create", "must be true or false", """disks/0/system="no" """);
        Add(cases, "create", "must be text", """disks/0/pool="" """);
        Add(cases, "create", "More than one observed disk reports the serial", """disks/2/serial="serial-a" """);
        Add(cases, "create", "unknown name 'size'", "disks/0/size=1");
        Add(cases, "create", "must be a mapping", "disks/0=null");
    }

    private static void Elsewhere(TheoryData<string, string, string[]> cases)
    {
        Add(cases, "create", "member of another pool", """importable=[{"name":"other","guid":"5","disks":["sda"]}]""");
        Add(cases, "create", "member of another pool", """pools=[{"name":"other","guid":"5","vdevs":{"data":[{"type":"stripe","disks":["sdb"]}]}}]""");
        Add(cases, "create", "declares a GUID but is neither imported nor importable", "pool/guid=12");
        Add(cases, "create", "belongs to a pool with another name", "pool/guid=5", "pool/recreate=true", """importable=[{"name":"other","guid":"5","disks":["sdc"]}]""");
        Add(cases, "create", "belongs to a pool with another name", "pool/guid=5", "pool/recreate=true", """pools=[{"name":"other","guid":5,"vdevs":{"data":[{"type":"stripe","disks":["sdc"]}]}}]""");
        Add(cases, "create", "carries a pool label", "pool/guid=5", "pool/recreate=true", """disks/0/pool="archive" """);
        Add(cases, "create", "lacks 'disks'", """importable=[{"name":"other","guid":"5"}]""");
        Add(cases, "create", "list each device once", """importable=[{"name":"other","guid":"5","disks":[]}]""");
        Add(cases, "create", "importable pool more than once", """importable=[{"name":"other","guid":"5","disks":["sdc"]},{"name":"other","guid":"5","disks":["sdc"]}]""");
    }

    private static void Imported(TheoryData<string, string, string[]> cases)
    {
        Add(cases, "imported", "another GUID than the declared one", "pool/guid=1");
        Add(cases, "imported", "topology differs", """pools/0/vdevs/data/0/disks=["sda","sdc"]""");
        Add(cases, "imported", "topology differs", """pools/0/vdevs/data/0/disks=["sda"]""");
        Add(cases, "imported", "topology differs", """pools/0/vdevs/data/0/type="stripe" """);
        Add(cases, "imported", "topology differs", """pools/0/vdevs/cache=[{"type":"stripe","disks":["sdc"]}]""");
        Add(cases, "imported", "topology differs", "pools/0/vdevs/data=[]");
        Add(cases, "imported", "not supported in the 'data' class", """pools/0/vdevs/data/0/type="draid" """);
        Add(cases, "imported", "unsupported class 'spare'", """pools/0/vdevs/spare=[]""");
        Add(cases, "imported", "list each device once", "pools/0/vdevs/data/0/disks=[]");
        Add(cases, "imported", "list each device once", """pools/0/vdevs/data/0/disks=["sda","sda"]""");
        Add(cases, "imported", "must be text", "pools/0/vdevs/data/0/disks/0=1");
        Add(cases, "imported", "unsigned decimal integer", "pools/0/guid=-1");
        Add(cases, "imported", "lacks 'guid'", "pools/0/guid=");
        Add(cases, "imported", "same pool name more than once", """pools/1={"name":"archive","guid":2,"vdevs":{"data":[{"type":"stripe","disks":["sdc"]}]}}""");
        Add(cases, "imported", "same pool GUID more than once", """pools/1={"name":"other","guid":"18446744073709551614","vdevs":{"data":[{"type":"stripe","disks":["sdc"]}]}}""");
        Add(cases, "imported", "same pool member device more than once", """pools/1={"name":"other","guid":2,"vdevs":{"data":[{"type":"stripe","disks":["sda"]}]}}""");
        Add(cases, "imported", "both imported and importable", """importable=[{"name":"archive","guid":"3","disks":["sdc"]}]""");
        Add(cases, "imported", "member of another pool", """pools/1={"name":"other","guid":2,"vdevs":{"data":[{"type":"stripe","disks":["sdc"]}]}}""", """pool/topology/data/0/disks/1={"id":"bay-c","serial":"serial-c"}""");
        Add(cases, "imported", "belongs to the pool 'other'", """disks/0/pool="other" """);
    }

    private static void Exported(TheoryData<string, string, string[]> cases)
    {
        Add(cases, "exported", "declares no GUID to import", "pool/guid=");
        Add(cases, "exported", "has the declared GUID", "pool/guid=5");
        Add(cases, "exported", "other disks than the declared ones", """importable/0/disks=["sda"]""");
        Add(cases, "exported", "other disks than the declared ones", """importable/0/disks=["sda","sdb","sdc"]""");
        Add(cases, "exported", "belongs to a pool with another name", """importable/1={"name":"other","guid":"9187","disks":["sdc"]}""");
        Add(cases, "exported", "belongs to the pool 'other'", """disks/1/pool="other" """);
        Add(cases, "exported", "holds system data", "disks/1/system=true");
    }
}
