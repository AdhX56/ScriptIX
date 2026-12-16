#!/usr/bin/env python3
"""Static guard: a two-way-by-default binding to a read-only view-model property crashes WPF at layout time
("A TwoWay or OneWayToSource binding cannot work on the read-only property ...").  The 2.9.4 Backup preview hit this.

Flags `Text` (TextBox, Run), `IsChecked`, `SelectedItem/SelectedValue/SelectedIndex` and `Value` bindings that
have no Mode= and whose target property is declared read-only everywhere it appears in the C# sources.
Usage: python3 t16_xaml_twoway_readonly.py [project_root]"""
import glob, os, re, sys
import xml.etree.ElementTree as ET

root = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
src = os.path.join(root, "src")

# every property declaration: name -> list of "has a public setter" flags
decl = {}
head_re = re.compile(r"public\s+(?:static\s+|virtual\s+|override\s+|new\s+)*[\w<>\[\],\.\? ]+?\s+(\w+)\s*(\{|=>)")
def block_end(text, i):          # i is the index of '{'; returns index after the matching '}'
    depth = 0
    while i < len(text):
        c = text[i]
        if c == "{": depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0: return i + 1
        i += 1
    return len(text)
for f in glob.glob(os.path.join(src, "**", "*.cs"), recursive=True):
    text = open(f, encoding="utf-8-sig").read()
    for m in head_re.finditer(text):
        name, opener = m.group(1), m.group(2)
        if opener == "=>":
            decl.setdefault(name, []).append(False); continue
        body = text[m.end() - 1:block_end(text, m.end() - 1)]
        # accessors sit at brace depth 1: strip nested {...} so setter *bodies* are not scanned
        flat, depth = [], 0
        for c in body:
            if c == "{": depth += 1; (flat.append(c) if depth == 1 else None)
            elif c == "}": (flat.append(c) if depth == 1 else None); depth -= 1
            elif depth == 1: flat.append(c)
        flat = "".join(flat)
        if not re.search(r"\b(get|set|init)\b", flat):   # a method/field/other block, not a property
            continue
        has_setter = bool(re.search(r"(?<![\w])(?:(?:public)\s+)?set\b", flat)) and not re.search(r"\b(private|protected|internal)\s+set\b", flat)
        decl.setdefault(name, []).append(has_setter)

TWO_WAY_ATTRS = {"Text", "IsChecked", "SelectedItem", "SelectedValue", "SelectedIndex", "Value"}
problems = []
for f in sorted(glob.glob(os.path.join(src, "**", "*.xaml"), recursive=True)):
    try: tree = ET.parse(f)
    except ET.ParseError as e:
        problems.append(f"{f}: XAML is not well-formed XML ({e})"); continue
    for el in tree.iter():
        tag = el.tag.split("}")[-1]
        for attr, val in el.attrib.items():
            a = attr.split("}")[-1]
            if a not in TWO_WAY_ATTRS: continue
            if a == "Text" and tag not in ("TextBox", "Run"): continue
            if a == "Value" and tag not in ("Slider",): continue
            m = re.fullmatch(r"\{Binding\s*([^,}]*)((?:,[^}]*)?)\}", val.strip())
            if not m: continue
            path = m.group(1).strip().removeprefix("Path=")
            opts = m.group(2)
            if re.search(r"Mode\s*=", opts) or not path or path == ".": continue
            last = re.sub(r"\[.*?\]", "", path.split(".")[-1])
            flags = decl.get(last)
            if flags and not any(flags):
                problems.append(f"{os.path.relpath(f, root)}: <{tag} {a}=\"{val}\"> binds two-way to read-only '{last}'; add Mode=OneWay")

if problems:
    print("FAIL"); print("\n".join(problems)); sys.exit(1)
print("ALL OK   no default two-way bindings to read-only properties (%d properties indexed)" % len(decl))
