"""Trích API, bảng, mã lỗi, event từ code vào docs/detail-design.

Chạy từ gốc repo:  python -X utf8 scripts/gen-detail-design.py [--check]
Chỉ thay phần nằm giữa hai dòng đánh dấu AUTO; phần viết tay giữ nguyên.
--check: không ghi, trả mã 1 nếu tài liệu đã cũ so với code.
"""
import functools
import html
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC, DOCS = ROOT / "src", ROOT / "docs" / "detail-design"
CONTRACTS = ROOT / "src/Contracts/MMS.Contracts"
BEGIN, END = "<!-- AUTO:BEGIN {} -->", "<!-- AUTO:END {} -->"
SERVICES = ["Identity", "MasterData", "Requisition", "Warehouse", "Procurement", "Notification", "Reporting"]
HTTP = {"BusinessRule": 422, "Conflict": 409, "Forbidden": 403, "NotFound": 404, "Unauthorized": 401}
DEFAULT_CODE = {"NotFound": "NOT_FOUND", "Forbidden": "FORBIDDEN", "Unauthorized": "UNAUTHORIZED", "Conflict": "CONFLICT"}

read = lambda p: p.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
code_files = lambda base: [p for p in sorted(base.rglob("*.cs")) if not {"obj", "bin"} & set(p.parts)]
cell = lambda s: re.sub(r"\s+", " ", s).replace("|", "\\|").strip()


@functools.lru_cache(maxsize=None)
def mask(text):
    """Che ruột chuỗi và chú thích bằng dấu cách, giữ nguyên độ dài, để đếm ngoặc cho đúng."""
    out, j, n = list(text), 0, len(text)

    def hide(a, b):
        for k in range(a, min(b, n)):
            if out[k] != "\n":
                out[k] = " "

    def string(j):
        """Vị trí ngay sau chuỗi bắt đầu ở dấu nháy j."""
        raw = re.match(r'"{3,}', text[j:j + 12])
        if raw:
            stop = text.find(raw.group(), j + len(raw.group()))
            return (stop if stop >= 0 else n) + len(raw.group())
        lead = text[max(0, j - 2):j]
        verbatim, interpolated = "@" in lead, "$" in lead
        k = j + 1
        while k < n:
            c = text[k]
            if c == "\\" and not verbatim:
                k += 2
            elif c == '"':
                if verbatim and text[k + 1:k + 2] == '"':
                    k += 2
                else:
                    return k + 1
            elif c == "{" and interpolated:
                if text[k + 1:k + 2] == "{":
                    k += 2
                    continue
                depth, k = 1, k + 1
                while k < n and depth:
                    if text[k] == '"':
                        k = string(k)
                        continue
                    depth += {"{": 1, "}": -1}.get(text[k], 0)
                    k += 1
            else:
                k += 1
        return n

    while j < n:
        if text.startswith("//", j):
            stop = text.find("\n", j)
            stop = n if stop < 0 else stop
        elif text.startswith("/*", j):
            stop = text.find("*/", j)
            stop = n if stop < 0 else stop + 2
        elif text[j] == '"':
            stop = string(j)
        elif text[j] == "'" and re.match(r"'(?:\\.[^']*|[^'\\])'", text[j:j + 10]):
            stop = j + re.match(r"'(?:\\.[^']*|[^'\\])'", text[j:j + 10]).end()
        else:
            j += 1
            continue
        hide(j, stop)
        j = stop
    return "".join(out)


def block(text, start, opener="{", closer="}", masked=None):
    """Đoạn từ dấu mở đầu tiên sau `start` tới ngay sau dấu đóng khớp với nó."""
    shown = mask(text) if masked is None else masked
    i, depth = shown.index(opener, start), 0
    for m in re.compile("[" + re.escape(opener + closer) + "]").finditer(shown, i):
        depth += 1 if m.group() == opener else -1
        if depth == 0:
            return i, m.end()
    raise ValueError("ngoặc không khớp")


def summary(before):
    """Phần <summary> ngay trên khai báo."""
    doc = re.search(r"((?:[ \t]*///.*\n)+)(?:[ \t]*\[.*\n|[ \t]*\n)*[ \t]*$", before)
    if not doc:
        return ""
    text = re.sub(r"^\s*///\s?", "", doc.group(1), flags=re.M)
    m = re.search(r"<summary>(.*?)</summary>", text, re.S)
    text = re.sub(r'<see cref="(?:[\w.]*\.)?(\w+)"\s*/>', r"\1", m.group(1) if m else "")
    text = html.unescape(re.sub(r"<[^>]+>", "", text)).split("\n\n")[0]
    return cell(re.sub(r"\s*\((?:spec|OQ-|v2 )[^)]*\)", "", text))


def camel(name):
    """Tên trường trong JSON, theo quy tắc của System.Text.Json."""
    run = re.match(r"[A-Z]+", name)
    if not run:
        return name
    n = len(run.group())
    n = n if n == 1 or n == len(name) or not name[n].isalpha() else n - 1
    return name[:n].lower() + name[n:]


POLICY, PERMS = {}, {}
for f in sorted(SRC.glob("Services/*/*/Common/Policies.cs")):
    names = dict(re.findall(r'const string (\w+)\s*=\s*"([^"]+)"', read(f)))
    POLICY.update(names)
    PERMS.update((names[k], re.findall(r'"([^"]+)"', v)) for k, v in re.findall(r"\[(\w+)\]\s*=\s*\[([^\]]*)\]", read(f)))
ERRORS = {}
for f in [SRC / "BuildingBlocks/MMS.BuildingBlocks/Domain/ErrorCodes.cs", *SRC.glob("Services/*/*/Common/*Errors.cs")]:
    ERRORS.update(re.findall(r'const string (\w+)\s*=\s*"([A-Z_]+)"', read(f)))

seed = read(SRC / "Services/Identity/MMS.Identity.Api/Database/05_seed.sql")
part = lambda table: seed[seed.index(f"INSERT INTO dbo.[{table}]"):].split("\nEND", 1)[0]
ROLE = dict(re.findall(r"^\((\d+),N'(\w+)'", part("Roles"), re.M))
PERM = dict(re.findall(r"^\((\d+),N'([\w.]+)'", part("Permissions"), re.M))
GRANTS = {}
for r, p in re.findall(r"^\((\d+),(\d+),", part("RolePermissions"), re.M):
    GRANTS.setdefault(PERM[p], []).append(ROLE[r])

EVENT_KEY = {}
for f in code_files(SRC / "BuildingBlocks") + code_files(CONTRACTS):
    for m in re.finditer(r"record (\w+)\((?:(?!record ).)*?RoutingKey => \"([^\"]+)\"", read(f), re.S):
        EVENT_KEY[m.group(1)] = m.group(2)
topology = read(next(p for p in code_files(CONTRACTS) if p.name == "EventTopology.cs"))
LISTENS = {q: re.findall(r"(\w+)\.RoutingKey", b) for q, b in re.findall(r"\[(\w+)Queue\]\s*=\s*\[(.*?)\]", topology, re.S)}


# Tên việc cho endpoint chưa có <summary> trong code, hoặc <summary> đã cũ.
NAMES = dict(line.split(" = ", 1) for line in """
GET /api/lookups/roles = Vai trò cho ô chọn
GET /api/roles = Danh sách vai trò kèm quyền
GET /api/users = Tìm người dùng
GET /api/users/{id} = Chi tiết người dùng
POST /api/users = Tạo người dùng
PUT /api/users/{id} = Sửa người dùng
POST /api/users/{id}/activate = Mở khóa tài khoản
POST /api/users/{id}/deactivate = Khóa tài khoản
POST /api/users/{id}/reset-password = Đặt lại mật khẩu
GET /api/departments = Tìm phòng ban
GET /api/departments/{id} = Chi tiết phòng ban
POST /api/departments = Tạo phòng ban
PUT /api/departments/{id} = Sửa phòng ban
GET /api/lookups/material-categories = Nhóm vật tư cho ô chọn
GET /api/lookups/units-of-measure = Đơn vị tính cho ô chọn
GET /api/lookups/suppliers = Nhà cung cấp cho ô chọn
GET /api/material-categories = Tìm nhóm vật tư
POST /api/material-categories = Tạo nhóm vật tư
PUT /api/material-categories/{id} = Sửa nhóm vật tư
POST /api/shortage-reasons = Tạo lý do thiếu
PUT /api/shortage-reasons/{id} = Sửa lý do thiếu
GET /api/suppliers = Tìm nhà cung cấp
GET /api/suppliers/{id} = Chi tiết nhà cung cấp
POST /api/suppliers = Tạo nhà cung cấp
PUT /api/suppliers/{id} = Sửa nhà cung cấp
POST /api/suppliers/{id}/activate = Dùng lại nhà cung cấp
POST /api/suppliers/{id}/deactivate = Ngừng dùng nhà cung cấp
GET /api/units-of-measure = Tìm đơn vị tính
POST /api/units-of-measure = Tạo đơn vị tính
PUT /api/units-of-measure/{id} = Sửa đơn vị tính
GET /api/warehouses = Tìm kho
GET /api/warehouses/{id} = Chi tiết kho kèm bin
POST /api/warehouses = Tạo kho
PUT /api/warehouses/{id} = Sửa kho
POST /api/issue-approval-rules = Tạo quy tắc duyệt
PUT /api/issue-approval-rules/{id} = Sửa quy tắc duyệt
DELETE /api/issue-approval-rules/{id} = Xóa quy tắc duyệt
GET /internal/dashboard = Phần số liệu của service này cho dashboard; gateway không mở ra ngoài
GET /api/inventory-alerts/expiry = Lô sắp hết hạn
GET /api/inventory-alerts/aging = Lô tồn lâu ngày
POST /api/inventory-alerts/packages/{packageId}/split = Tách một kiện thành hai
GET /api/iqc = Danh sách phiếu kiểm
POST /api/iqc = Tạo phiếu kiểm; kiện (nếu có) chuyển sang Quarantine
POST /api/iqc/{id}/complete = Ghi kết quả kiểm; phần đạt sinh lệnh cất hàng
GET /api/putaway = Danh sách lệnh cất hàng
POST /api/putaway/{id}/complete = Xác nhận đã cất vào bin
GET /api/stocktakes = Danh sách phiên kiểm kê
GET /api/stocktakes/{id} = Chi tiết phiên kèm từng lô
POST /api/stocktakes = Mở phiên, chụp số hệ thống của từng lô
POST /api/stocktakes/lines/{lineId}/count = Ghi số đếm của một lô
POST /api/stocktakes/{id}/submit = Trình duyệt
POST /api/stocktakes/{id}/approve = Duyệt và áp chênh lệch vào tồn
POST /api/stocktakes/{id}/cancel = Hủy phiên
GET /api/vendor-returns = Danh sách phiếu trả nhà cung cấp
GET /api/vendor-returns/{id} = Chi tiết phiếu trả
POST /api/vendor-returns = Tạo phiếu trả
POST /api/vendor-returns/{id}/approve = Duyệt phiếu trả
POST /api/vendor-returns/{id}/dispatch = Xuất hàng trả, trừ tồn
POST /api/vendor-returns/{id}/complete = Đóng phiếu trả
POST /api/vendor-returns/{id}/cancel = Hủy phiếu trả
GET /api/purchase-orders/{id}/packages = Kiện của một đơn mua
GET /api/inbound-requests/{id}/packages = Kiện của một phiếu nhập
POST /api/inbound-requests/{id}/receive = Chốt một đợt nhận của phiếu nhập
GET /api/inbound-requests/{id}/discrepancies = Sai lệch nhận hàng của phiếu nhập
POST /api/inbound-requests/{id}/discrepancies = Ghi sai lệch cho phiếu nhập
GET /api/purchase-requests/low-stock-suggestions = Gợi ý mua theo tồn dưới mức tối thiểu
GET /api/po-month/suggestions = Gợi ý kế hoạch tháng
POST /api/receiving/{purchaseOrderId}/lines/{detailId}/shortage-reason = Chọn hoặc bỏ chọn lý do thiếu cho một dòng
POST /api/issue-requests/{id}/cancel = Hủy phiếu, hoàn tiền nếu đã giữ. Phiếu GPS đã duyệt thì phải chờ kho trả lời
GET /api/receiving/{purchaseOrderId} = Bảng nhận hàng của một đơn mua
POST /api/receiving/{purchaseOrderId}/confirm = Chốt đợt nhận: tạo lô, cộng tồn; có thể đóng thiếu
POST /api/sap/batches/{batchId}/adjustments = Ghi điều chỉnh cho một vật tư bị lệch
POST /api/purchase-orders = Tạo đơn mua nháp
PUT /api/purchase-orders/{id} = Sửa đơn mua nháp; cần header If-Match
GET /api/sap/periods = Các kỳ kế toán
POST /api/sap/periods = Mở kỳ mới
GET /api/sap/batches = Các lần nạp file
GET /api/sap/batches/{batchId} = Chi tiết một lần nạp
GET /api/sap/batches/{batchId}/adjustments = Các điều chỉnh của lần nạp
GET /api/inbound-requests = Tìm phiếu nhập
GET /api/inbound-requests/{id} = Chi tiết phiếu nhập
POST /api/inbound-requests = Tạo phiếu nhập nháp
PUT /api/inbound-requests/{id} = Sửa phiếu nhập nháp
POST /api/inbound-requests/{id}/submit = Trình phiếu nhập
POST /api/inbound-requests/{id}/cancel = Hủy phiếu nhập; đã gửi thì phải chờ kho trả lời
GET /api/po-month = Danh sách kế hoạch tháng
GET /api/po-month/{id} = Chi tiết kế hoạch kèm đơn đã sinh
POST /api/po-month = Tạo kế hoạch tháng
PUT /api/po-month/{id} = Sửa kế hoạch nháp
POST /api/po-month/{id}/submit = Trình kế hoạch
POST /api/po-month/{id}/approve = Duyệt kế hoạch
POST /api/po-month/{id}/close = Đóng kế hoạch
GET /api/purchase-orders/{id} = Chi tiết đơn mua
POST /api/purchase-orders/{id}/submit = Trình đơn mua
POST /api/purchase-orders/{id}/cancel = Hủy đơn mua; đã gửi thì phải chờ kho trả lời
GET /api/purchase-requests = Tìm yêu cầu mua
GET /api/purchase-requests/{id} = Chi tiết yêu cầu mua
POST /api/purchase-requests = Tạo yêu cầu mua
PUT /api/purchase-requests/{id} = Sửa yêu cầu mua nháp
POST /api/purchase-requests/{id}/submit = Trình yêu cầu mua
POST /api/purchase-requests/{id}/approve = Duyệt yêu cầu mua
POST /api/purchase-requests/{id}/reject = Từ chối yêu cầu mua
POST /api/purchase-requests/{id}/cancel = Hủy yêu cầu mua
""".strip().splitlines())


class Service:
    def __init__(self, name):
        self.name = name
        self.dir = SRC / "Services" / name / f"MMS.{name}.Api"
        self.methods, self.validators, self.records, self.controllers = {}, {}, {}, []
        self.members = {}  # lớp -> {tên field: kiểu}, để biết _x.Foo() thuộc lớp nào
        for f in code_files(self.dir):
            text = read(f)
            for m in re.finditer(r"record (?:struct )?(\w+)\s*\(", text):
                a, b = block(text, m.end() - 1, "(", ")")
                self.records[m.group(1)] = text[a + 1:b - 1]
            for m in re.finditer(r"class \w+\s*:\s*AbstractValidator<(\w+)>", text):
                a, b = block(text, m.end())
                self.validators[m.group(1)] = text[a:b]
            for m in re.finditer(r"class (\w+)", text):
                try:
                    a, b = block(text, m.end())
                except ValueError:
                    continue
                kind, body = m.group(1), text[a:b]
                owned = self.members.setdefault(kind, {})
                owned.update((n, t) for t, n in re.findall(r"readonly (\w+)(?:<[^>\n]*>)?\s+(\w+)\s*[;=]", body))
                owned.update((n, t) for t, n in re.findall(r"(\w+)(?:<[^>\n]*>)?\s+(\w+)\s*[,)]", text[m.end():a]))
                if kind.endswith("Controller"):
                    self.controller(f, kind, text[:m.start()], body)
                elif not kind.endswith(("Repository", "Validator", "Dto")):
                    self.collect(kind, body)

    def collect(self, kind, body):
        pattern = r"\n    (?:public|private|internal|protected)[^\n=;{(]*?\b(\w+)(?:<\w+>)?\s*\("
        for m in re.finditer(pattern, body):
            try:
                _, stop = block(body, m.end() - 1, "(", ")")
                rest = body[stop:]
                lead = re.match(r"\s*(?:where [^\n{=]+)?\s*(=>|\{)", rest)
                if not lead:
                    continue
                if lead.group(1) == "{":
                    a, b = block(rest, 0)
                else:
                    a, b, depth = lead.end(), None, 0
                    for i, c in enumerate(mask(rest)[lead.end():], lead.end()):
                        depth += (c in "({[") - (c in ")}]")
                        if c == ";" and depth == 0:
                            b = i
                            break
                self.methods.setdefault((kind, m.group(1)), "")
                self.methods[(kind, m.group(1))] += rest[a:b]
            except ValueError:
                pass

    def controller(self, f, kind, head, body):
        route = re.findall(r'\[Route\("([^"]+)"\)\]', head[-900:])
        base = "/" + (route[-1] if route else "api/" + kind[:-10].lower())
        inherited = re.findall(r"\[Authorize\(Policy = ([^)]+)\)\]", head[-900:])
        actions = []
        for m in re.finditer(r"((?:[ \t]*\[[^\n]*\]\s*\n)+)[ \t]*public (?:async )?[^\n(]*?(\w+)\s*\(", body):
            verb = re.search(r"\[Http(\w+)(?:\(\"([^\"]*)\"\))?", m.group(1))
            if not verb:
                continue
            a, b = block(body, m.end() - 1, "(", ")")
            rest = body[b:]
            tail = rest[:(re.search(r"\n    (?:\[|///|public)|\Z", rest).start())]
            own = re.findall(r"\[Authorize\(Policy = ([^)]+)\)\]", m.group(1))
            path = base + ("/" + verb.group(2) if verb.group(2) else "")
            actions.append(dict(
                verb=verb.group(1).upper(), path=re.sub(r":int|:guid", "", path), args=body[a + 1:b - 1], tail=tail,
                anonymous="AllowAnonymous" in m.group(1), summary=summary(body[:m.start(1)]),
                policies=[self.policy(p) for p in (own or inherited[-1:])]))
        self.controllers.append((kind, f, summary(head), actions))

    @staticmethod
    def policy(raw):
        raw = raw.strip()
        return raw.strip('"') if raw.startswith('"') else POLICY[raw.split(".")[-1]]

    def closure(self, text, owner):
        """Mã của mọi hàm trong service này mà `text` (thuộc lớp `owner`) gọi tới, kể cả gọi gián tiếp."""
        seen, queue, out = set(), [(owner, text)], []
        while queue:
            kind, body = queue.pop()
            out.append(body)
            for q, name in re.findall(r"(?:(\w+)\.)?\b(\w+)(?:<\w+>)?\s*\(", body):
                # q là field thì lấy kiểu của nó; là tên lớp (hàm tĩnh) thì dùng luôn.
                key = (kind if q in ("", "this") else self.members.get(kind, {}).get(q, q), name)
                if key in self.methods and key not in seen:
                    seen.add(key)
                    queue.append((key[0], self.methods[key]))
        return "\n".join(out)

    def failures(self, text):
        found = {}
        for m in re.finditer(r"new (BusinessRule|Conflict|Forbidden|NotFound|Unauthorized)Exception\s*\(", text):
            try:
                a, b = block(text, m.end() - 1, "(", ")")
            except ValueError:
                continue
            args = text[a + 1:b - 1]
            code = re.search(r"\b(?:ErrorCodes|\w+Errors)\.(\w+)", args)
            code = ERRORS[code.group(1)] if code else DEFAULT_CODE.get(m.group(1), "BUSINESS_RULE")
            if m.group(1) == "NotFound" and "AuditEntityTypes" in args:
                message = "Không tìm thấy bản ghi"
            else:
                literal = args.split("? ", 1)[0] if '? "' in args else args
                message = "".join(re.findall(r'"((?:[^"\\]|\\.)*)"', literal)) or "—"
            message = re.sub(r"\{([^{}]*)\}", lambda x: "{" + (re.findall(r"[A-Za-z]\w*", x.group(1).split(":")[0]) or ["…"])[-1] + "}", message)
            found.setdefault((HTTP[m.group(1)], code), []).append(cell(message))
        return {k: list(dict.fromkeys(v)) for k, v in sorted(found.items())}


ALL = {n: Service(n) for n in SERVICES}


def fields(record):
    out, depth, cur = [], 0, ""
    for c in re.sub(r"//[^\n]*|/\*.*?\*/", "", record, flags=re.S) + ",":
        depth += c in "<([" 
        depth -= c in ">)]"
        if c == "," and depth == 0:
            cur = re.sub(r"\[[^\]]*\]\s*", "", cur).strip()
            m = re.match(r"([\w<>?,.\s\[\]]+?)\s+(\w+)(?:\s*=\s*(.+))?$", cur)
            if m:
                out.append((camel(m.group(2)), m.group(1), m.group(3)))
            cur = ""
        else:
            cur += c
    return out


def rules(service, record):
    out = {}
    for m in re.finditer(r"RuleFor(?:Each)?\(\w+ => \w+\.(\w+)[^)]*\)(.*?);", service.validators.get(record, ""), re.S):
        name = camel(m.group(1))
        chain = re.sub(r"\.(WithMessage|WithName|Cascade|WithErrorCode|OverridePropertyName)\((?:[^()]|\([^()]*\))*\)", "", m.group(2))
        parts = [cell(p) for p in re.findall(r"\.(\w+(?:<\w+>)?\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))", chain)]
        out.setdefault(name, []).extend(p for p in parts if p not in out.get(name, []))
    return out


def body_table(service, record, seen):
    lines = [f"`{record}`", "", "| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |", "|---|---|---|---|"]
    checks, nested = rules(service, record), []
    for name, kind, default in fields(service.records[record]):
        need = "Không" if "?" in kind or default is not None else "Có"
        lines.append(f"| `{name}` | `{cell(kind)}` | {need} | {', '.join(f'`{r}`' for r in checks.get(name, [])) or '—'} |")
        nested += [n for n in re.findall(r"\w+", kind) if n in service.records and n not in seen]
    for n in dict.fromkeys(nested):
        seen.add(n)
        lines += [""] + body_table(service, n, seen)
    return lines


def endpoints(service, names):
    s, out, failures = ALL[service], [], {}
    chosen = [c for n in names for c in s.controllers if c[0] == n + "Controller"]
    assert len(chosen) == len(names), (service, names, [c[0] for c in s.controllers])
    out += ["### Danh sách", "", "| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |", "|---|---|---|---|---|"]
    details = []
    for kind, f, doc, actions in chosen:
        for a in actions:
            api = f"`{a['verb']} {a['path']}`"
            if a["anonymous"] or not a["policies"]:
                policy, perms, roles = "—", "—", "Không cần đăng nhập" if a["anonymous"] or kind == "AuthController" and a["verb"] == "POST" and "logout" not in a["path"] else "Mọi người đã đăng nhập"
            else:
                codes = [c for p in a["policies"] for c in PERMS.get(p, [p])]
                granted = [r for r in ROLE.values() if any(r in GRANTS.get(c, []) for c in codes)]
                policy = ", ".join(f"`{p}`" for p in a["policies"])
                perms, roles = ", ".join(f"`{c}`" for c in codes), ", ".join(granted) or "—"
            code = s.closure(a["tail"], kind)
            errs = s.failures(code)
            for k, v in errs.items():
                failures.setdefault(k, []).extend(x for x in v if x not in failures.get(k, []))
            params = fields(a["args"].replace("\n", " "))
            records = [t.strip("?") for _, t, _ in params if t.strip("?") in s.records]
            name = NAMES.get(f"{a['verb']} {a['path']}") or a["summary"]
            assert name, f"Thiếu tên cho {a['verb']} {a['path']}: thêm <summary> hoặc vào NAMES"
            out.append(f"| {api} | {name or '—'} | {policy} | {perms} | {roles} |")
            events = [e for e in dict.fromkeys(re.findall(r"new (\w+)\(", code)) if e in EVENT_KEY]
            if a["verb"] == "GET" and not errs:
                continue
            d = [f"#### {a['verb']} {a['path']}", ""]
            if name:
                d += [name, ""]
            if records and a["verb"] != "GET":
                seen = set(records)
                for r in dict.fromkeys(records):
                    d += body_table(s, r, seen) + [""]
            if errs:
                d += ["| HTTP | Mã lỗi | Khi nào |", "|---|---|---|"]
                d += [f"| {h} | `{c}` | {'<br>'.join(v)} |" for (h, c), v in errs.items()] + [""]
            if events:
                d += ["Phát event: " + ", ".join(f"`{EVENT_KEY[e]}`" for e in events) + ".", ""]
            audits = list(dict.fromkeys(re.findall(r"AuditActions\.(\w+)", code)))
            if audits and a["verb"] != "GET":
                d += ["Ghi audit: " + ", ".join(f"`{x}`" for x in audits) + ".", ""]
            if len(d) > (4 if name else 2):
                details += d
    out += ["", "Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.", "", "### Chi tiết", ""] + details
    return out


def tables(service, names):
    sql = "\n".join(read(p) for p in sorted((ALL[service].dir / "Database").glob("*.sql")))
    out = [f"Database `MMS_{service}`.", ""]
    for name in names:
        m = re.search(rf"CREATE TABLE (?:dbo\.)?\[?{name}\]?\s*\(", sql)
        assert m, (service, name)
        a, b = block(sql, m.end() - 1, "(", ")", re.sub(r"--[^\n]*|/\*.*?\*/", lambda c: " " * len(c.group()), sql, flags=re.S))
        rows, rules_ = [], []
        depth, cur = 0, ""
        for c in re.sub(r"--[^\n]*|/\*.*?\*/", "", sql[a + 1:b - 1], flags=re.S) + ",":
            depth += c == "("
            depth -= c == ")"
            if c == "," and depth == 0:
                cur = cell(cur)
                if re.match(r"CONSTRAINT|PRIMARY|UNIQUE|INDEX", cur):
                    rules_.append(cur)
                elif cur:
                    col = re.match(r"\[?(\w+)\]?\s+(AS\s.+|[\w]+(?:\s*\([^)]*\))?)(.*)", cur)
                    kind, rest = col.group(2), col.group(3)
                    default = re.search(r"DEFAULT\s*\((.*)\)", rest)
                    null = "Không" if "NOT NULL" in rest or kind.startswith("AS") else "Có"
                    note = " ".join(x for x in ["IDENTITY" if "IDENTITY" in rest else "", "khóa chính" if "PRIMARY KEY" in rest else ""] if x)
                    rows.append(f"| `{col.group(1)}` | `{kind}` | {null} | {f'`{default.group(1)}`' if default else '—'} | {note or '—'} |")
                cur = ""
            else:
                cur += c
        out += [f"### `{name}`", "", "| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |", "|---|---|---|---|---|"] + rows + [""]
        rules_ += [cell(i) for i in re.findall(rf"CREATE (?:UNIQUE )?(?:NONCLUSTERED )?INDEX [^;]*? ON (?:dbo\.)?\[?{name}\]?\s*\([^;]*?;", sql)]
        rules_ = [r for r in rules_ if not re.match(r"CONSTRAINT \[?PK_", r)]
        if rules_:
            out += ["Ràng buộc và chỉ mục:", ""] + [f"- `{r.rstrip(';')}`" for r in rules_] + [""]
    return out


def events():
    out = ["| Event | Từ | Tới | Nội dung |", "|---|---|---|---|"]
    for f in code_files(SRC / "BuildingBlocks") + code_files(CONTRACTS):
        text = read(f)
        for m in re.finditer(r"public sealed record (\w+)\s*\(", text):
            if m.group(1) not in EVENT_KEY:
                continue
            e = m.group(1)
            sender = [n for n in SERVICES if EVENT_KEY[e].startswith(n.lower() + ".")] or ["mọi service"]
            to = [q for q, evs in LISTENS.items() if e in evs]
            a, b = block(text, m.end() - 1, "(", ")")
            out.append(f"| `{EVENT_KEY[e]}`<br>`{e}` | {', '.join(sender) or '—'} | {', '.join(to)} | {', '.join(f'`{x[0]}`' for x in fields(text[a+1:b-1]))} |")
    return out


def error_codes():
    out = ["| Mã | HTTP | Service |", "|---|---|---|"]
    use = {}
    for n, s in ALL.items():
        for (h, c), _ in s.failures("\n".join(read(f) for f in code_files(s.dir))).items():
            use.setdefault(c, (set(), []))
            use[c][0].add(h)
            use[c][1].append(n)
    return out + [f"| `{c}` | {', '.join(map(str, sorted(h)))} | {', '.join(dict.fromkeys(n))} |" for c, (h, n) in sorted(use.items())]


def permissions():
    out = ["| Quyền | " + " | ".join(ROLE.values()) + " |", "|---|" + "---|" * len(ROLE)]
    return out + [f"| `{p}` | " + " | ".join("✓" if r in GRANTS.get(p, []) else "" for r in ROLE.values()) + " |" for p in PERM.values()]


def tables_of(service):
    names = []
    for p in sorted((ALL[service].dir / "Database").glob("*.sql")):
        names += re.findall(r"CREATE TABLE (?:dbo\.)?\[?(\w+)\]?\s*\(", read(p))
    return [n for n in dict.fromkeys(names) if n[0] not in "#@"]


def table_list():
    out = ["| Service | Bảng riêng | Bản sao | Hạ tầng |", "|---|---|---|---|"]
    infra = {"OutboxMessages", "InboxMessages", "PublishedSnapshots", "SchemaVersions"}
    for n in SERVICES:
        t = tables_of(n)
        show = lambda xs: ", ".join(f"`{x}`" for x in xs) or "—"
        out.append(f"| {n} | {show([x for x in t if x not in infra and not x.endswith('Replicas')])} | {show([x for x in t if x.endswith('Replicas')])} | {show([x for x in t if x in infra])} |")
    return out


def throws(service, *prefixes):
    """Lỗi do thủ tục SQL tự ném (50001 → 404, 50002 → 409, 50003 → 422)."""
    out = ["| Thủ tục | HTTP | Khi nào |", "|---|---|---|"]
    for p in sorted((ALL[service].dir / "Database").glob("*.sql")):
        for part in re.split(r"(?=CREATE OR ALTER PROCEDURE)", read(p)):
            name = re.match(r"CREATE OR ALTER PROCEDURE dbo\.(\w+)", part)
            if name and name.group(1).startswith(tuple(f"usp_{x}" for x in prefixes)):
                for n, msg in re.findall(r"THROW (5000[123]), N'([^']+)'", part):
                    out.append(f"| `{name.group(1)}` | { {'50001': 404, '50002': 409, '50003': 422}[n] } | {cell(msg)} |")
    return out


def routes():
    text = read(ROOT / "frontend/mms-web/src/app/app.routes.ts")
    out = ["| Đường dẫn | Màn hình | Quyền (có một là vào được) |", "|---|---|---|"]
    prefix = ""
    for m in re.finditer(r"\n( *)path: '([^']*)',(.*?)(?=\n *path: '|\Z)", text, re.S):
        rest = m.group(3)
        if "children:" in rest:
            prefix = m.group(2)
            continue
        title = re.search(r"title: '([^'·]+)", rest)
        if "loadComponent" not in rest or not title:
            continue
        inside = len(m.group(1)) >= 8
        path = "/" + "/".join(x for x in ([prefix] if inside else []) + [m.group(2)] if x)
        guard = re.search(r"permissionGuard\(\s*\[([^\]]*)\]", rest)
        need = re.findall(r"[A-Z][\w.]+", guard.group(1)) if guard else []
        out.append(f"| `{path}` | {title.group(1).strip()} | {', '.join(f'`{x}`' for x in need) or '—'} |")
    return out


MAKERS = {"api": lambda *a: endpoints(a[0], a[1:]), "tables": lambda *a: tables(a[0], a[1:]), "events": lambda: events(),
          "throws": throws, "routes": routes, "errors": lambda: error_codes(), "permissions": lambda: permissions(), "table-list": lambda: table_list()}

if __name__ == "__main__":
    stale = []
    for f in sorted(DOCS.parent.rglob("*.md")):
        text = read(f)
        def fill(m):
            kind, *args = m.group(1).split()
            return "\n".join([BEGIN.format(m.group(1)), "", *MAKERS[kind](*args), "", END.format(m.group(1))]).replace("\n\n\n", "\n\n")
        new = re.sub(r"<!-- AUTO:BEGIN (.+?) -->.*?<!-- AUTO:END \1 -->", fill, text, flags=re.S)
        if new != text:
            stale.append(f.name)
            if "--check" not in sys.argv:
                f.write_text(new, encoding="utf-8", newline="\n")
    print("Đã cũ:" if "--check" in sys.argv else "Đã cập nhật:", ", ".join(stale) or "không có")
    sys.exit(1 if stale and "--check" in sys.argv else 0)
