# Project Life Cycle – Process flowcharts (Mermaid)

> Text format for AI and humans. Renders on GitHub, GitLab, Notion, Obsidian, VS Code, mermaid.live.

**Legend:** `([ ])` start/end · `{ }` decision · `[[ ]]` step with a sub-process · `[/ /]` document/input · dotted = hand-off to another team or wait/rework loop

## Interpretation notes

1. After a revision (2.c) the flow continues to quoting (2.d) once quantity is available; it does not loop back to review.
2. When quantity is missing (2.a), the drawing proceeds with Qty=1 + 'TBD' while the OEM take-off runs in parallel; the quantity is applied at 2.c.ii.
3. When a WPS is missing, after the advice e-mail reply the flow returns to WPS matching (3.b.ii).
4. AI review (SP-08) runs as a parallel track. It starts when a step listed in step_forms.json › review_triggers completes. The main flow does not wait, except at the gate steps in review_gates (2.e send package, 4 release), which need the review finished or a written waiver.

## OVERALL PROCESS – PROJECT LIFE CYCLE

```mermaid
flowchart LR
    n_S(["Receive project<br/>(location)"])
    n_P1["1  PROJECT INTAKE<br/>• Define scope & phase<br/>• Create PRJ-# (may be blank) & ES-#<br/>• Review layout & project info<br/>• Raise RFI / ask PM<br/>Output: Project codes, clear scope"]
    n_P2["2  ESTIMATING<br/>• Prelim Shop Drawing – Rev 0 (IFA)<br/>• Quantity / OEM take-off, Cover Page<br/>• Send for review ⟲ revise until OK<br/>• Quoting (GP from PM, SAP, buy-out)<br/>Output: Prelim SD + Quoting package"]
    n_P3["3  PRODUCTION<br/>• Receive signed SD / PM e-mail<br/>• Pick up comments or self-check<br/>• Assign WPS (assembly level)<br/>• Drawings Rev 1, DXF, NC1, Cover Page<br/>Output: Production package – Rev 1 (IFF)"]
    n_P4["4  RELEASE<br/>• Confirm release phase<br/>• Release assembly IDs<br/>• Mark assembly / part IDs (no duplicates)<br/>• Record in database<br/>Output: Database updated"]
    n_E(["End of<br/>life cycle"])
    n_SA["Sales Admin<br/>(separate flow)"]
    n_OEM["OEM take-off<br/>(quantity)"]
    n_PM["PM<br/>(RFI, GP, approval)"]
    n_S --> n_P1
    n_P1 -->|Scope OK| n_P2
    n_P2 -->|SD approved| n_P3
    n_P3 -->|Package complete| n_P4
    n_P4 --> n_E
    n_P2 -.->|Quoting pkg| n_SA
    n_OEM -.->|Quantity| n_P2
    n_PM -.-> n_P1
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_S,n_E term
    class n_SA,n_OEM,n_PM ext
    class n_P1,n_P2,n_P3,n_P4 phase
```

## DETAILED PROCESS – PROJECT LIFE CYCLE

```mermaid
flowchart TD
    n_S(["START<br/>Receive project (location)"])
    n_sa["Sales Admin<br/>(separate flow)"]
    n_E(["END"])
    subgraph g_p1["1. PROJECT INTAKE – SCOPE & PHASE"]
        direction TB
        n_a1["1. Define project scope & phase"]
        n_a2["1.a Create project code PRJ-# (may be blank)<br/>& phase code ES-#"]
        n_a3["1.b Review layout & project info"]
        n_d1{"Info complete<br/>& clear?"}
        n_a4["Raise RFI<br/>or ask PM"]
    end
    subgraph g_p2["2. PHASE ESTIMATING"]
        direction TB
        n_b1[["2.a Create Prelim Shop Drawing<br/>Rev 0: Issue for Approval"]]
        n_d2{"Quantity<br/>available?"}
        n_b2["2.a.i Enter quantity<br/>on drawing"]
        n_b3["2.a.ii Set Qty = #quot;1#quot;<br/>+ note #quot;TBD#quot;"]
        n_b3b[["Notify OEM take-off<br/>(see SP-01)"]]
        n_b4["2.a.iii Create Cover Page"]
        n_b5["2.b Send Shop Drawing for review"]
        n_d3{"Revision<br/>required?"}
        n_b6["2.c.i Revise<br/>Shop Drawing"]
        n_d4{"Quantity<br/>available?"}
        n_b7["2.c.ii Update quantity"]
        n_b8["Wait until<br/>quantity is ready"]
        n_gp[/"GP from PM"/]
        n_b9[["2.d Prepare quoting (see SP-03)"]]
        n_b10["2.d.i Check stock sizes in SAP"]
        n_b11["2.d.ii Check vendor buy-out list"]
        n_b12["2.d.iii Create quoting package"]
        n_b13["2.e Combine Prelim SD + quoting<br/>into one package & send"]
        n_b14["END OF ESTIMATING PHASE"]
    end
    subgraph g_p3["3. PHASE PRODUCTION"]
        direction TB
        n_c1["3.a Receive Shop Drawing signed by client<br/>or confirmation e-mail from PM"]
        n_d5{"Any<br/>comments?"}
        n_c2["3.a.i Pick up comments<br/>→ create production drawing"]
        n_c3["3.a.ii Self-check,<br/>keep Shop Drawing file as is"]
        n_d6{"Model data<br/>available?"}
        n_c4["3.a.ii.1 Cross-check Shop Drawing<br/>against project data / model"]
        n_c5["3.b.i Filter all welds<br/>at assembly level"]
        n_c6["3.b.ii Match & pull WPS list"]
        n_d7{"WPS for<br/>all welds?"}
        n_c7["3.b.iii E-mail for advice:<br/>new WPS / confirm usable WPS"]
        n_c8["3.b Record WPS on<br/>production drawing & Cover Page"]
        n_c9[["3.c Generate production (see SP-06)"]]
        n_o1[/"Production drawings<br/>Rev 1: Issue for Fabrication"/]
        n_o2[/"DXF plate files<br/>• single  • nested"/]
        n_o3[/"DSTV NC1<br/>(profiles + plates)"/]
        n_o4[/"Cover Page<br/>+ WPS hyperlinks"/]
    end
    subgraph g_p4["4. RELEASE"]
        direction TB
        n_e1["4. Confirm release phase,<br/>release assembly IDs"]
        n_e2["4.a Mark assembly & part IDs<br/>(avoid duplicate numbering)"]
        n_e3["4.b Record in database"]
    end
    n_S --> n_a1
    n_a1 --> n_a2
    n_a2 --> n_a3
    n_a3 --> n_d1
    n_d1 -->|No| n_a4
    n_a4 -.-> n_a3
    n_d1 -->|Yes| n_b1
    n_b1 --> n_d2
    n_d2 -->|Yes| n_b2
    n_d2 -->|No| n_b3
    n_b3 -.-> n_b3b
    n_b2 --> n_b4
    n_b3 --> n_b4
    n_b4 --> n_b5
    n_b5 --> n_d3
    n_d3 -->|Yes| n_b6
    n_d3 -->|No| n_b9
    n_b6 --> n_d4
    n_d4 -->|Yes| n_b7
    n_d4 -->|No| n_b8
    n_b8 -.-> n_d4
    n_b7 --> n_b9
    n_gp -.-> n_b9
    n_b9 --> n_b10
    n_b10 --> n_b11
    n_b11 --> n_b12
    n_b12 -.-> n_sa
    n_b12 --> n_b13
    n_b13 --> n_b14
    n_b14 --> n_c1
    n_c1 --> n_d5
    n_d5 -->|Yes| n_c2
    n_d5 -->|No| n_c3
    n_c3 --> n_d6
    n_d6 -->|Yes| n_c4
    n_d6 -->|No| n_c5
    n_c4 --> n_c5
    n_c2 --> n_c5
    n_c5 --> n_c6
    n_c6 --> n_d7
    n_d7 -->|Yes| n_c8
    n_d7 -->|No| n_c7
    n_c7 -.-> n_c6
    n_c8 --> n_c9
    n_c9 --> n_o1
    n_o1 --> n_e1
    n_c9 --> n_o2
    n_o2 --> n_e1
    n_c9 --> n_o3
    n_o3 --> n_e1
    n_c9 --> n_o4
    n_o4 --> n_e1
    n_e1 --> n_e2
    n_e2 --> n_e3
    n_e3 --> n_E
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a1,n_a2,n_a3,n_a4 p1
    class n_b2,n_b3,n_b4,n_b5,n_b6,n_b7,n_b8,n_b10,n_b11,n_b12,n_b13,n_b14 p2
    class n_c1,n_c2,n_c3,n_c4,n_c5,n_c6,n_c7,n_c8 p3
    class n_e1,n_e2,n_e3 p4
    class n_d1,n_d2,n_d3,n_d4,n_d5,n_d6,n_d7 dec
    class n_S,n_E term
    class n_sa ext
```

## SP-01  QUANTITY & OEM TAKE-OFF (2.a)

```mermaid
flowchart TD
    n_s(["Create Prelim Shop Drawing<br/>(Rev 0)"])
    n_d1{"Quantity<br/>available?"}
    n_a1["Enter quantity on drawing"]
    n_a2["Set Qty = #quot;1#quot; + note #quot;TBD#quot;"]
    n_a3["Notify OEM take-off"]
    n_d2{"OEM has a<br/>project-creation<br/>request?"}
    n_a4["Wait for OEM package"]
    n_a5["Ask OEM to create<br/>Tally Spec-Non"]
    n_a6[/"Receive quantity from OEM<br/>→ used in step 2.c.ii"/]
    n_a7["2.a.iii Create Cover Page"]
    n_e(["→ 2.b Send for review"])
    n_s --> n_d1
    n_d1 -->|Yes| n_a1
    n_d1 -->|No| n_a2
    n_a2 --> n_a3
    n_a3 --> n_d2
    n_d2 -->|Yes| n_a4
    n_d2 -->|No| n_a5
    n_a5 --> n_a4
    n_a4 --> n_a6
    n_a1 --> n_a7
    n_a2 --> n_a7
    n_a7 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a1,n_a2,n_a3,n_a4,n_a5,n_a7 p2
    class n_d1,n_d2 dec
    class n_s,n_e term
```

## SP-02  SHOP DRAWING REVIEW & REVISION (2.b – 2.c)

```mermaid
flowchart TD
    n_s(["2.b Send Shop Drawing for review"])
    n_d1{"Revision<br/>required?"}
    n_a1["2.c.i Revise Shop Drawing"]
    n_d2{"Quantity<br/>available?"}
    n_a2["2.c.ii Update quantity<br/>on drawing"]
    n_a3["Wait until quantity is ready<br/>(from OEM – SP-01)"]
    n_e(["→ 2.d Prepare quoting"])
    n_s --> n_d1
    n_d1 -->|Yes| n_a1
    n_d1 -->|No| n_e
    n_a1 --> n_d2
    n_d2 -->|Yes| n_a2
    n_d2 -->|No| n_a3
    n_a3 -.-> n_d2
    n_a2 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a1,n_a2,n_a3 p2
    class n_d1,n_d2 dec
    class n_s,n_e term
```

## SP-03  QUOTING & ESTIMATING CLOSE-OUT (2.d – 2.e)

```mermaid
flowchart TD
    n_s(["2.d Start quoting"])
    n_d1{"GP received<br/>from PM?"}
    n_a0["Request GP from PM"]
    n_a1["2.d.i Check stock sizes in SAP"]
    n_a2["2.d.ii Check vendor buy-out list"]
    n_a3["2.d.iii Create quoting package"]
    n_sa["Send to Sales Admin team<br/>(separate flow)"]
    n_a4["2.e Combine Prelim Shop Drawing<br/>+ quoting into one package & send"]
    n_e(["END OF ESTIMATING PHASE"])
    n_s --> n_d1
    n_d1 -->|No| n_a0
    n_a0 -.-> n_d1
    n_d1 -->|Yes| n_a1
    n_a1 --> n_a2
    n_a2 --> n_a3
    n_a3 -.-> n_sa
    n_a3 --> n_a4
    n_a4 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a0,n_a1,n_a2,n_a3,n_a4 p2
    class n_d1 dec
    class n_s,n_e term
    class n_sa ext
```

## SP-04  RECEIVING APPROVED SHOP DRAWING (3.a)

```mermaid
flowchart TD
    n_s(["Receive client-signed Shop Drawing<br/>or PM e-mail"])
    n_d1{"Any<br/>comments?"}
    n_a1["3.a.i Pick up comments"]
    n_a2["Create production drawing"]
    n_a3["3.a.ii Self-check"]
    n_a4["Keep Shop Drawing file as is"]
    n_a5["3.a.ii.1 Review existing<br/>project data"]
    n_d2{"Model data<br/>available?"}
    n_a6["Cross-check Shop Drawing<br/>against model"]
    n_e(["→ 3.b Assign WPS"])
    n_s --> n_d1
    n_d1 -->|Yes| n_a1
    n_d1 -->|No| n_a3
    n_a1 --> n_a2
    n_a3 --> n_a4
    n_a4 --> n_a5
    n_a5 --> n_d2
    n_d2 -->|Yes| n_a6
    n_d2 -->|No| n_e
    n_a6 --> n_e
    n_a2 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a1,n_a2,n_a3,n_a4,n_a5,n_a6 p3
    class n_d1,n_d2 dec
    class n_s,n_e term
```

## SP-05  WPS ASSIGNMENT (3.b)

```mermaid
flowchart TD
    n_s(["Start 3.b"])
    n_a1["3.b.i Filter all welds in project<br/>at assembly level"]
    n_a2["3.b.ii Match & pull WPS list"]
    n_d1{"WPS found<br/>for all welds?"}
    n_a3["3.b.iii E-mail for advice:<br/>• create a new WPS, or<br/>• confirm which WPS is usable"]
    n_a4[/"Receive reply"/]
    n_a5["Record WPS on production drawing<br/>and Cover Page"]
    n_e(["→ 3.c Generate production"])
    n_s --> n_a1
    n_a1 --> n_a2
    n_a2 --> n_d1
    n_d1 -->|Yes| n_a5
    n_d1 -->|No| n_a3
    n_a3 --> n_a4
    n_a4 -.-> n_a2
    n_a5 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a1,n_a2,n_a3,n_a5 p3
    class n_d1 dec
    class n_s,n_e term
```

## SP-06  PRODUCTION PACKAGE GENERATION (3.c)

```mermaid
flowchart TD
    n_s(["Start 3.c"])
    n_a0["Generate production"]
    n_o1["3.c.i Production drawings<br/>Rev 1: Issue for Fabrication"]
    n_o2["3.c.ii DXF plate files"]
    n_o21[/"1. Single files"/]
    n_o22[/"2. Nested files"/]
    n_o3["3.c.iii DSTV NC1 files<br/>(profiles + plates)"]
    n_o4["3.c.iv Cover Page<br/>+ WPS hyperlinks"]
    n_a9["Production package complete"]
    n_e(["→ 4. Release"])
    n_s --> n_a0
    n_a0 --> n_o1
    n_a0 --> n_o2
    n_a0 --> n_o3
    n_a0 --> n_o4
    n_o2 --> n_o21
    n_o2 --> n_o22
    n_o1 --> n_a9
    n_o21 --> n_a9
    n_o22 --> n_a9
    n_o3 --> n_a9
    n_o4 --> n_a9
    n_a9 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a0,n_o1,n_o2,n_o3,n_o4,n_a9 p3
    class n_s,n_e term
```

## SP-07  RELEASE (4)

```mermaid
flowchart TD
    n_s(["Production package complete"])
    n_a1["4. Confirm release phase"]
    n_a2["Release assembly IDs"]
    n_a3["4.a Mark assembly & part IDs<br/>(avoid duplicate numbering)"]
    n_a4["4.b Record in database"]
    n_db[("Project database")]
    n_e(["END"])
    n_s --> n_a1
    n_a1 --> n_a2
    n_a2 --> n_a3
    n_a3 --> n_a4
    n_a4 -.-> n_db
    n_a4 --> n_e
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_a1,n_a2,n_a3,n_a4 p4
    class n_s,n_e term
```

## SP-08  AI REVIEW OF AN OUTPUT (parallel track)

```mermaid
flowchart TD
    n_s(["Output ready<br/>(trigger step done)"])
    n_a1["Collect inputs<br/>(phase data, scope, RFI,<br/>model summary, notes)"]
    n_a2["AI review of the output<br/>(findings: page, reason, source)"]
    n_d1{"Any<br/>findings?"}
    n_a3["Checker accepts / rejects<br/>each finding"]
    n_a4["Accepted → markups on the output<br/>Rejected → note 'not an issue'"]
    n_d2{"Blocking findings<br/>still open?"}
    n_a5["Fix the output<br/>(in the main flow)"]
    n_e(["Review passed<br/>→ gate opens"])
    n_s --> n_a1
    n_a1 --> n_a2
    n_a2 --> n_d1
    n_d1 -->|No| n_e
    n_d1 -->|Yes| n_a3
    n_a3 --> n_a4
    n_a4 --> n_d2
    n_d2 -->|No| n_e
    n_d2 -->|Yes| n_a5
    n_a5 -.-> n_a2
    classDef p1 fill:#E3F2FD,stroke:#1565C0
    classDef p2 fill:#FFF3E0,stroke:#E65100
    classDef p3 fill:#E8F5E9,stroke:#2E7D32
    classDef p4 fill:#F3E5F5,stroke:#6A1B9A
    classDef dec fill:#FFFDE7,stroke:#F9A825
    classDef term fill:#263238,stroke:#263238,color:#fff
    classDef ext fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5
    classDef phase fill:#FFFFFF,stroke:#37474F,text-align:left
    classDef ai fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3
    class n_d1,n_d2 dec
    class n_s,n_e term
    class n_a1,n_a2 ai
```
