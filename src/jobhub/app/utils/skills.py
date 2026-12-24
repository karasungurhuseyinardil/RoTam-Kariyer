"""İlan metninden yetkinlik çıkarmak için sözlük. Kaynağın verdiği etiketler ayrıca eklenir."""

import re

from app.utils.text import fold

# Görünen ad → aksansız küçük harfli metinde aranan ifade. None ise adın kendisi aranır.
_SKILLS: dict[str, str | None] = {
    "Python": None,
    "Java": r"java(?!script)",
    "JavaScript": r"javascript|\bes6\b",
    "TypeScript": None,
    "C#": r"(?<!\w)c#",
    "C++": r"(?<!\w)c\+\+",
    ".NET": r"(?<!\w)(?:asp)?\.net(?!\w)",
    "PHP": None,
    "Laravel": None,
    "Ruby on Rails": r"ruby on rails",
    "Kotlin": None,
    "Swift": r"swift(?:ui)?",
    "Rust": None,
    "Scala": None,
    "Go": r"golang",
    "Dart": None,
    "Flutter": None,
    "React": r"react(?:\.?js)?(?! native)",
    "React Native": None,
    "Angular": r"angular(?:js)?",
    "Vue.js": r"vue(?:\.?js)?",
    "Next.js": r"next\.?js",
    "Node.js": r"node\.?js",
    "NestJS": r"nest\.?js",
    "Django": None,
    "Flask": None,
    "FastAPI": None,
    "Spring Boot": r"spring ?boot",
    "HTML": r"html5?",
    "CSS": r"css3?",
    "Tailwind CSS": r"tailwind(?: ?css)?",
    "GraphQL": None,
    "REST API": r"rest(?:ful)? ?(?:api|servis|service)s?",
    "Microservices": r"microservices?|mikro ?servis\w*",
    "SQL": r"(?<!no)(?<!my)sql(?! server)",
    "PostgreSQL": r"postgres(?:ql)?",
    "MySQL": None,
    "SQL Server": r"(?:ms ?)?sql server|mssql",
    "Oracle": None,
    "MongoDB": None,
    "Redis": None,
    "Elasticsearch": r"elastic ?search",
    "Kafka": None,
    "RabbitMQ": None,
    "Docker": None,
    "Kubernetes": r"kubernetes|\bk8s\b",
    "Terraform": None,
    "Ansible": None,
    "Jenkins": None,
    "CI/CD": r"ci ?/ ?cd",
    "AWS": r"aws|amazon web services",
    "Azure": None,
    "Google Cloud": r"google cloud|gcp",
    "Linux": None,
    "Git": r"git(?:hub|lab)?",
    "Machine Learning": r"machine learning|makine ogrenme\w*",
    "PyTorch": None,
    "TensorFlow": None,
    "Pandas": None,
    "Apache Spark": r"(?:apache |py)spark",
    "Airflow": None,
    "Power BI": r"power ?bi",
    "Tableau": None,
    "Excel": r"(?:ms |microsoft )?excel(?! in\b)",
    "MS Office": r"(?:ms|microsoft) office|office program\w*",
    "SAP": None,
    "ABAP": None,
    "Salesforce": None,
    "Jira": None,
    "Agile": r"agile|cevik metodoloji\w*",
    "Scrum": None,
    "Selenium": None,
    "Unity": r"unity(?:3d)?",
    "Unreal Engine": r"unreal(?: engine)?",
    "Android": None,
    "iOS": None,
    "Figma": None,
    "Photoshop": None,
    "Illustrator": r"adobe illustrator|illustrator",
    "Google Analytics": None,
    "SEO": None,
    "Google Ads": r"google ads|adwords",
    "AutoCAD": None,
    "SolidWorks": None,
    "Revit": None,
    "PLC": None,
    "MATLAB": None,
    "Logo": r"logo (?:tiger|go|erp|muhasebe)\w*",
    "Netsis": None,
    "Mikro": r"mikro (?:muhasebe|erp|programi)",
    "Forklift": r"forklift\w*",
    "CNC": None,
    "Argon kaynağı": r"argon kayna\w*|tig kayna\w*",
    "Gazaltı kaynağı": r"gaz ?alti\w*|mig ?/? ?mag",
    "B sınıfı ehliyet": r"b sinifi (?:ehliyet|surucu belge\w*)",
    "Ön muhasebe": r"on muhasebe",
    "Bordro": r"bordro\w*|payroll",
    "HACCP": None,
    "İş sağlığı ve güvenliği": r"is sagligi ve guvenligi|\bisg\b",
    "İngilizce": r"ingilizce|(?:fluent|advanced|good|proficien\w+|strong|written|spoken)[\w ,]{0,30} english|english (?:proficiency|skills|level)",
    "Almanca": r"almanca|german language|fluent german",
    "Rusça": r"rusca|russian",
    "Arapça": r"arapca|arabic",
}
_PATTERNS = [(name, re.compile(rf"(?<!\w)(?:{raw or re.escape(fold(name))})(?![\w#+])")) for name, raw in _SKILLS.items()]
_BY_KEY = {fold(name): name for name in _SKILLS}
_ALIASES = {
    "react js": "React",
    "reactjs": "React",
    "react.js": "React",
    "nodejs": "Node.js",
    "vue": "Vue.js",
    "vuejs": "Vue.js",
    "golang": "Go",
    "postgres": "PostgreSQL",
    "k8s": "Kubernetes",
    "gcp": "Google Cloud",
    "english": "İngilizce",
    "microsoft excel": "Excel",
    "ms excel": "Excel",
    "nextjs": "Next.js",
    "csharp": "C#",
    "dotnet": ".NET",
}


def canonical_skill(raw: str) -> str | None:
    value = " ".join(raw.replace("-", " ").split()) if "-" in raw and " " not in raw else " ".join(raw.split())
    if not value or len(value) > 60:
        return None
    key = fold(value)
    return _BY_KEY.get(key) or _ALIASES.get(key) or value


def extract_skills(text: str, tags: list[str]) -> list[str]:
    folded = fold(text)
    found = {fold(s): s for s in map(canonical_skill, tags[:25]) if s}
    for name, pattern in _PATTERNS:
        if pattern.search(folded):
            found.setdefault(fold(name), name)
    return sorted(found.values(), key=fold)[:30]
