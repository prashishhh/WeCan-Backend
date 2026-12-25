"""Fail closed when a project or required suite falls out of the solution."""
from pathlib import Path
import json
import re
import sys
import xml.etree.ElementTree as ET


def require(condition, message):
    if not condition:
        raise SystemExit(message)


if len(sys.argv) == 1:
    reference = Path("docs/get-current-user.md")
    for guide in (Path("docs/CODING_STANDARD.md"), Path("docs/FEATURE_TEMPLATE.md"), Path("README.md"), reference):
        require(guide.is_file(), f"Missing contributor guide: {guide}")
        links = re.findall(r"\]\(([^)]+)\)", guide.read_text())
        if guide != reference:
            require(str(reference.relative_to(guide.parent)) in links, f"{guide} must link the reference feature")
        for link in links:
            if not link.startswith("https://"):
                require((guide.parent / link.split("#")[0]).exists(), f"Broken link in {guide}: {link}")
    projects = {Path(node.attrib["Path"]) for node in ET.parse("WeCan.slnx").iter("Project")}
    on_disk = {p for p in Path(".").rglob("*.csproj") if not {"bin", "obj"}.intersection(p.parts)}
    require(projects == on_disk, f"Solution membership mismatch: {projects ^ on_disk}")
    layers = {"Domain", "Application", "Infrastructure", "Api"}
    required = {Path(f"src/WeCan.{x}/WeCan.{x}.csproj") for x in layers}
    require({p for p in projects if p.parts[0] != "tests"} == required,
            "Unexpected production project. Review the dependency rules before adding layers.")
    for project in projects:
        require(project.with_name("packages.lock.json").is_file(), f"Missing lock file for {project}")
else:
    results = Path(sys.argv[1])
    suites = set()
    executed = set()
    for report in results.rglob("*.trx"):
        tree = ET.parse(report)
        passed = {result.attrib["testId"] for result in tree.iterfind(".//{*}UnitTestResult")
                  if result.attrib["outcome"] == "Passed"}
        for test in tree.iterfind(".//{*}UnitTest"):
            if test.attrib["id"] not in passed:
                continue
            assembly = Path(test.attrib["storage"]).name.lower()
            suites.add(assembly)
            if assembly == "wecan.api.integrationtests.dll":
                method = test.find("{*}TestMethod")
                executed.add((method.attrib["className"].split(".")[-1], method.attrib["name"].split("(")[0]))
        counts = tree.find(".//{*}Counters").attrib
        require(int(counts["passed"]) > 0 and counts["total"] == counts["passed"],
                f"Missing, skipped or failed tests in {report.name}")
    for suite in ("architecturetests", "api.integrationtests", "domain.tests", "application.tests"):
        require(f"wecan.{suite}.dll" in suites, f"No results for {suite}")

    for check in ("EachRouteHasAPolicyAndApplicationHandlerAsync", "NoUnreviewedAnonymousRoutesAsync",
                  "OpenApiMatchesReviewedContractAsync"):
        require(("ApiPolicyTests", check) in executed, f"Missing policy check: {check}")

    for path, operations in json.loads(Path("contracts/openapi.json").read_text())["paths"].items():
        for operation in operations.values():
            if not isinstance(operation, dict) or "operationId" not in operation:
                continue
            suite = operation["operationId"] + "Tests"
            for test in ("SuccessAsync", "DeniedAsync"):
                require((suite, test) in executed, f"{path} requires a passing {suite}.{test}")
