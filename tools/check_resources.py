"""Checks that every resource key LanShifter's XAML and code look up actually exists.

    python tools/check_resources.py

WPF only reports a missing StaticResource when the window opens, so this catches it at build time.
Also checks that English and Persian define the same strings and that every string used exists.
"""
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "src", "LanShifter")
errors = []

def read(p):
    return open(p, encoding="utf-8").read()

xaml_files, cs_files = [], []
for d, _, files in os.walk(ROOT):
    if "/obj" in d or "/bin" in d:
        continue
    for f in files:
        if f.endswith(".xaml"):
            xaml_files.append(os.path.join(d, f))
        elif f.endswith(".cs"):
            cs_files.append(os.path.join(d, f))

defined = set()
for p in xaml_files:
    defined |= set(re.findall(r'x:Key="([^"]+)"', read(p)))
strings = {}
for lang in ("en", "fa"):
    strings[lang] = set(re.findall(r'x:Key="s\.([^"]+)"', read(os.path.join(ROOT, "Strings", lang + ".xaml"))))
if strings["en"] != strings["fa"]:
    errors.append("English and Persian differ: " + str(strings["en"] ^ strings["fa"]))

for p in xaml_files:
    text = read(p)
    for kind, key in re.findall(r'\{(StaticResource|DynamicResource) ([^}\s]+)\}', text):
        if key not in defined:
            errors.append(f"{os.path.relpath(p, ROOT)}: {kind} {key} is not defined")

used_strings = set()
for p in cs_files:
    text = read(p)
    for key in re.findall(r'(?:FindResource|TryFindResource)\("([^"]+)"\)', text):
        if key not in defined:
            errors.append(f"{os.path.relpath(p, ROOT)}: FindResource(\"{key}\") is not defined")
    used_strings |= set(re.findall(r'Loc\.[TF]\("([A-Za-z0-9]+)"', text))
    used_strings |= set(re.findall(r'"s\.([A-Za-z0-9]+)"', text))
    # Keys chosen at run time: string literals assigned to variables named key/action.
    used_strings |= set(re.findall(r'\b(?:key|action) = "([A-Za-z0-9]+)"', text))
    used_strings |= set(re.findall(r'Loc\.T\(Settings\.KeyVisible \? "([A-Za-z]+)" : "([A-Za-z]+)"\)', text) and
                        sum(re.findall(r'Loc\.T\(Settings\.KeyVisible \? "([A-Za-z]+)" : "([A-Za-z]+)"\)', text), ()))
for key in sorted(used_strings):
    if key not in strings["en"]:
        errors.append(f"string s.{key} is used but not defined")

if errors:
    print("\n".join(errors))
    sys.exit(1)
print(f"OK: {len(defined)} resources, {len(strings['en'])} strings in each language, {len(used_strings)} used from code.")
