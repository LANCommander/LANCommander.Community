import { test } from "node:test";
import assert from "node:assert/strict";
import * as setup from "../src/LANCommander.Community.Server.Mcp/Pages/setup.mjs";

const { copy } = setup;

test("module no longer handles LANCommander passwords or session tokens", () => {
    assert.deepEqual(Object.keys(setup), ["copy"]);
});

test("copy writes exact value and propagates clipboard failures", async () => {
    let copied;
    Object.defineProperty(globalThis, "navigator", {
        configurable: true, value: { clipboard: { writeText: async value => { copied = value; } } }
    });
    await copy("token");
    assert.equal(copied, "token");
    navigator.clipboard.writeText = async () => { throw new Error("denied"); };
    await assert.rejects(copy("token"), /denied/);
});
