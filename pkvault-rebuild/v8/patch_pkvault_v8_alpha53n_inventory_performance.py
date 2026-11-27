"""PKVault alpha53n: avoid blocking item operations on unrelated query refetches.
Run after alpha53m. Preserve full authoritative inventory responses and pending actions.
"""
from pathlib import Path
import sys
import re

OLD = "await queryClient.invalidateQueries();"
NEW = "await refreshInventoryActions(queryClient);"
HELPER = """// Inventory mutation responses already contain authoritative state.
type InventoryQueryClient = ReturnType<typeof useQueryClient>;
async function refreshInventoryActions(queryClient: InventoryQueryClient) {
    // Mark related and unrelated caches stale for their next normal use,
    // without forcing every active query to issue another HTTP request.
    await queryClient.invalidateQueries({ refetchType: 'none' });
    // The pending-action timeline must still refresh after each mutation.
    await queryClient.invalidateQueries({ queryKey: ['/api/storage/action'] });
}

"""
def patch_page(text):
    anchor = "export const InventoryPage"
    if text.count(anchor) != 1:
        raise RuntimeError("InventoryPage export anchor changed")
    if text.count(OLD) != 7:
        raise RuntimeError(f"Expected seven inventory mutation refreshes, got {text.count(OLD)}")
    updated = text.replace(OLD, NEW).replace(anchor, HELPER + anchor, 1)
    assert updated.count(NEW) == 7
    assert OLD not in updated
    return updated

def patch_service(text):
    # Scope the timing diagnostic to the authoritative state builder.
    # No persistent inventory cache, SQL, transaction, or save changes.
    marker = "public async Task<ItemInventoryStateDTO> GetState()"
    if text.count(marker) != 1:
        raise RuntimeError("ItemBankService.GetState anchor changed")
    start = text.index(marker)
    match = re.match(r"public async Task<ItemInventoryStateDTO> GetState\(\)\s*\{", text[start:])
    if not match:
        raise RuntimeError("Unexpected GetState declaration")
    end = start + match.end()
    # All source methods use four-space indentation. The next method/field
    # starts only after GetState's matching four-space closing brace.
    close = text.index("\n    }", end)
    body = text[end:close]
    wrapped = ("\n        var inventoryStateTimer = System.Diagnostics.Stopwatch.StartNew();"
               "\n        try\n        {"
               + "".join("\n" + ("    " + line if line else "") for line in body.split("\n")[1:])
               + "\n        }\n        finally\n        {"
               "\n            if (inventoryStateTimer.ElapsedMilliseconds >= 250)"
               "\n                System.Diagnostics.Trace.TraceWarning($\"PKVault inventory GetState took {inventoryStateTimer.ElapsedMilliseconds} ms\");"
               "\n        }")
    return text[:end] + wrapped + text[close:]

def self_test():
    fixture = "import { useQueryClient } from 'x';\nexport const InventoryPage = () => {\n" + ("    " + OLD + "\n") * 7 + "};\n"
    out = patch_page(fixture)
    assert out.count(NEW) == 7 and out.count("refetchType: 'none'") == 1
    assert out.count("queryKey: ['/api/storage/action']") == 1
    for bad in (fixture.replace(OLD, "", 1), fixture + OLD):
        try:
            patch_page(bad)
        except RuntimeError:
            pass
        else:
            raise AssertionError("Unexpected mutation count not rejected")
    service = "    public async Task<ItemInventoryStateDTO> GetState()\n    {\n        if (true)\n        {\n            return await Get();\n        }\n        return await Other();\n    }\n    public void Next() {}\n"
    result = patch_service(service)
    assert result.count("inventoryStateTimer") == 3
    assert "return await Get();" in result and "return await Other();" in result
    assert result.endswith("    public void Next() {}\n")
    print("PASS: inventory refresh scope and slow state diagnostic patch guards")

if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        self_test()
    else:
        root = Path(sys.argv[1])
        page = root / "frontend/src/inventory/inventory-page.tsx"
        service = root / "PKVault.Core/storage/services/ItemBankService.cs"
        updated_page = patch_page(page.read_text(encoding="utf-8"))
        updated_service = patch_service(service.read_text(encoding="utf-8"))
        page.write_text(updated_page, encoding="utf-8")
        service.write_text(updated_service, encoding="utf-8")
        print("PKVault alpha53n: seven inventory mutations now avoid global refetch")
