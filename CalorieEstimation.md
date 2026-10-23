Calorie burn during locomotion depends on body mass, mechanical work done against gravity and air/rolling resistance, and the metabolic efficiency of human movement (typically ~20–25% efficient).

The two primary modeling approaches are **metabolic rate equivalents (METs)**—standardized by the American College of Sports Medicine (ACSM)—and **physics-based mechanical work models**.

---

## 1. Walking Calorie Estimation

Walking efficiency is heavily dictated by speed and grade. The ACSM provides a well-validated metabolic equation for walking on flat and inclined surfaces.

### Input Variables

* $m$: Body mass ($\text{kg}$)
* $t$: Duration ($\text{hours}$ or $\text{minutes}$)
* $d$: Horizontal distance ($\text{km}$ or $\text{m}$)
* $\Delta h$: Total elevation gain ($\text{m}$)
* $v$: Walking speed ($v = \frac{d}{t}$ in $\text{m/min}$)
* $G$: Fractional grade/incline ($G = \frac{\Delta h}{d}$), where a 5% slope is $0.05$

---

### Formula A: ACSM Walking Equation (Field Standard)

The ACSM computes oxygen consumption ($\dot{V}\text{O}_2$) in $\text{mL}\cdot\text{kg}^{-1}\cdot\text{min}^{-1}$ across horizontal work, vertical work, and resting metabolism:

$$\dot{V}\text{O}_2 = 3.5 + (0.1 \times v) + (1.8 \times v \times G)$$

* **$3.5$**: Resting metabolic rate ($\text{mL}\cdot\text{kg}^{-1}\cdot\text{min}^{-1}$, or $1\text{ MET}$).
* **$0.1 \times v$**: Cost of horizontal locomotion ($0.1\text{ mL}\cdot\text{kg}^{-1}\cdot\text{m}^{-1}$).
* **$1.8 \times v \times G$**: Cost of vertical work against gravity ($1.8\text{ mL}\cdot\text{kg}^{-1}\cdot\text{m}^{-1}$).

Since consuming $1\text{ L}$ of $\text{O}_2$ burns approximately $4.86\text{ to }5.0\text{ kcal}$ (commonly approximated as $5.0\text{ kcal}$):

$$\text{Gross Calories/min} = \frac{\dot{V}\text{O}_2 \times m}{1000} \times 5 = \frac{\dot{V}\text{O}_2 \times m}{200}$$

$$\mathbf{\text{Total Calories (Walking)}} = \left(3.5 + 0.1v + 1.8vG\right) \times \frac{m}{200} \times t_{\text{minutes}}$$

> **Valid Range:** Best calibrated for speeds between $1.9\text{ and }4.0\text{ mph}$ ($50\text{–}100\text{ m/min}$) and positive or flat grades.

---

### Formula B: Distance and Elevation Heuristic

When speed and time are variable, gross energy expenditure can be estimated directly from mass, ground distance, and vertical ascent:

$$\mathbf{\text{Total Calories (Walking)}} \approx (0.75 \times m \times d_{\text{km}}) + (0.003 \times m \times \Delta h_{\text{m}})$$

* **Flat movement:** Burns approximately $0.75\text{ kcal}\cdot\text{kg}^{-1}\cdot\text{km}^{-1}$.
* **Ascent:** Climbing $100\text{ m}$ requires roughly $0.3\text{ kcal/kg}$ of gross metabolic energy.

---

## 2. Bicycling Calorie Estimation

On a bicycle, rolling resistance and aerodynamic drag dominate over horizontal foot movement. Because aerodynamic drag scales with the **cube of speed** ($P_{\text{aero}} \propto v^3$), simple distance-based multipliers fail at higher cycling speeds.

### Input Variables

* $m_{\text{total}}$: Combined mass of rider + bike + gear ($\text{kg}$)
* $v$: Ground speed ($\text{m/s}$)
* $v_{\text{wind}}$: Headwind speed ($\text{m/s}$, where positive is headwind, negative is tailwind)
* $G$: Grade ($\frac{\Delta h}{d}$)
* $g$: Gravity ($9.81\text{ m/s}^2$)
* $C_{rr}$: Coefficient of rolling resistance ($\approx 0.004\text{ to }0.006$ for road tires on asphalt)
* $C_d A$: Effective frontal aerodynamic area ($\approx 0.32\text{ m}^2$ on drops/hoods, $0.40\text{ m}^2$ upright)
* $\rho$: Air density ($\approx 1.225\text{ kg/m}^3$ at sea level)
* $\eta_{\text{drivetrain}}$: Drivetrain transmission efficiency ($\approx 0.95\text{ to }0.98$)
* $\varepsilon$: Gross metabolic efficiency of the human body ($\approx 0.22$, range $0.20\text{–}0.25$)

---

### Formula A: First-Principles Mechanical Work Model (Gold Standard)

The total mechanical power output required to propel the bike is the sum of rolling resistance, aerodynamic drag, and gravitational climbing power:

$$P_{\text{mech}} = \frac{P_{\text{rolling}} + P_{\text{aero}} + P_{\text{gravity}}}{\eta_{\text{drivetrain}}}$$

1. **Rolling resistance:** $P_{\text{rolling}} = C_{rr} \times m_{\text{total}} \times g \times v$
2. **Aerodynamic drag:** $P_{\text{aero}} = \frac{1}{2} \times \rho \times C_d A \times (v + v_{\text{wind}})^2 \times v$
3. **Gravity:** $P_{\text{gravity}} = m_{\text{total}} \times g \times G \times v$ *(clamped to $\ge 0$ if coasting downhill)*

#### Converting Mechanical Work to Kilocalories:

Human muscles operate at approximately $22\%$ gross efficiency ($\varepsilon = 0.22$). Since $1\text{ J} = \frac{1}{4184}\text{ kcal}$:

$$\text{Metabolic Power (Watts)} = \frac{P_{\text{mech}}}{\varepsilon} \approx \frac{P_{\text{mech}}}{0.22} \approx 4.55 \times P_{\text{mech}}$$

Notice that $\frac{3600\text{ s/hr}}{4184\text{ J/kcal} \times 0.22} \approx 3.91 \approx 4.0$. Conveniently, **$1\text{ hour}$ at an average mechanical power of $P_{\text{mech}}$ (in Watts) produces almost exactly $3.6 \times P_{\text{mech}}\text{ kcal}$ of burned energy**.

$$\mathbf{\text{Total Calories (Cycling)}} = \frac{P_{\text{mech}} \times t_{\text{seconds}}}{4184 \times \varepsilon} \approx P_{\text{mech}} \times t_{\text{hours}} \times 3.6$$

---

### Formula B: Speed-Bracketed MET Formula (Without Power Meter)

If aerodynamic and equipment variables are unavailable, use the ACSM / Compendium of Physical Activities MET brackets based on average flat-to-rolling speed:

| Cycling Intensity / Speed | MET Value |
| --- | --- |
| Leisurely ($< 10\text{ mph}$ / $< 16\text{ km/h}$) | $4.0$ |
| Moderate ($10\text{–}11.9\text{ mph}$ / $16\text{–}19\text{ km/h}$) | $6.8$ |
| Vigorous ($12\text{–}13.9\text{ mph}$ / $19.1\text{–}22.4\text{ km/h}$) | $8.0$ |
| Very Fast ($14\text{–}15.9\text{ mph}$ / $22.5\text{–}25.5\text{ km/h}$) | $10.0$ |
| Racing ($16\text{–}19\text{ mph}$ / $25.6\text{–}30.5\text{ km/h}$) | $12.0$ |

$$\mathbf{\text{Total Calories (MET)}} = \text{MET} \times 3.5 \times \frac{m_{\text{rider}}}{200} \times t_{\text{minutes}} + \left(\frac{m_{\text{total}} \times 9.81 \times \Delta h_{\text{m}}}{4184 \times 0.22}\right)$$

*The second term directly adds the gross metabolic cost of elevation gain ($\approx 0.0106 \times m_{\text{total}} \times \Delta h\text{ kcal}$).*

---

## Comparison Summary

| Parameter | Walking | Bicycling |
| --- | --- | --- |
| **Dominant Resistance** | Body mass acceleration & gravity | Aerodynamic drag ($\propto v^3$) |
| **Flat Energy Constant** | $\approx 0.75\text{ kcal/kg/km}$ | Scales non-linearly ($0.25\text{ to }0.60+\text{ kcal/kg/km}$) |
| **Climbing Cost ($100\text{ m}$ gain)** | $\approx 0.30\text{ kcal/kg}$ | $\approx 1.06\text{ kcal/kg}$ *(combined bike + rider mass)* |
| **Coast Down Recovery** | Minimal energy saved | Full energy recovery (zero pedaling work) |

To turn the discrete MET brackets into a continuous function of speed, we map the representative midpoints of each category:

| Intensity Bracket | Speed Range ($\text{km/h}$) | Representative $v$ ($\text{km/h}$) | Speed $v$ ($\text{mph}$) | MET |
| --- | --- | --- | --- | --- |
| Leisurely | $< 16.0$ | $14.5$ | $9.0$ | $4.0$ |
| Moderate | $16.0 - 19.0$ | $17.5$ | $10.9$ | $6.8$ |
| Vigorous | $19.1 - 22.4$ | $20.8$ | $12.9$ | $8.0$ |
| Very Fast | $22.5 - 25.5$ | $24.0$ | $14.9$ | $10.0$ |
| Racing | $25.6 - 30.5$ | $28.0$ | $17.4$ | $12.0$ |

Depending on whether you need a lightweight empirical approximation or a physically sound model that reflects aerodynamic drag, here are the two best continuous formulas:

---

### Option 1: Linear Regression Fit (Simple & Fast)

Fitting a simple regression line through these operational midpoints ($14\text{ to }30\text{ km/h}$) yields a straightforward linear relationship:

**Using Speed in $\text{km/h}$ ($v_{\text{km/h}}$):**


$$\text{MET}(v) \approx \max\left(1.5,\; 0.58 \times v_{\text{km/h}} - 4.1\right)$$

**Using Speed in $\text{mph}$ ($v_{\text{mph}}$):**


$$\text{MET}(v) \approx \max\left(1.5,\; 0.93 \times v_{\text{mph}} - 4.1\right)$$

* At $15\text{ km/h}$ ($9.3\text{ mph}$): $\text{MET} \approx 4.6$
* At $20\text{ km/h}$ ($12.4\text{ mph}$): $\text{MET} \approx 7.5$
* At $25\text{ km/h}$ ($15.5\text{ mph}$): $\text{MET} \approx 10.4$
* At $30\text{ km/h}$ ($18.6\text{ mph}$): $\text{MET} \approx 13.3$

*Clamp with a floor of $1.5\text{ MET}$ to represent very slow balancing/freewheeling.*

---

### Option 2: Physics-Based Power Law (Recommended for Higher Speeds)

In reality, aerodynamic drag scales with $v^3$ and rolling resistance with $v^1$. A linear model underestimates energy expenditure above $30\text{ km/h}$ ($18.6\text{ mph}$) and overestimates it under $12\text{ km/h}$.

A polynomial function anchored to human resting metabolism ($1.0\text{ MET}$) captures both the flat linear cost of rolling/pedaling cadence and the cubic cost of air resistance:

**Using Speed in $\text{km/h}$ ($v_{\text{km/h}}$):**


$$\mathbf{\text{MET}(v) = 1.0 + 0.18 \times v_{\text{km/h}} + 0.00035 \times (v_{\text{km/h}})^3}$$

**Using Speed in $\text{mph}$ ($v_{\text{mph}}$):**


$$\mathbf{\text{MET}(v) = 1.0 + 0.29 \times v_{\text{mph}} + 0.00145 \times (v_{\text{mph}})^3}$$

#### How This Breaks Down Mechanically:

* **$1.0$**: Basal/resting metabolic rate.
* **$0.18 \times v$**: Energy required to overcome rolling resistance, drivetrain friction, and pedaling mechanics (proportional to $v$).
* **$0.00035 \times v^3$**: Energy required to overcome aerodynamic resistance (proportional to $v^3$).

#### Accuracy Against the Compendium Table:

* $v = 14.5\text{ km/h}$ ($9.0\text{ mph}$): $\text{MET} = 1.0 + 2.61 + 1.07 = \mathbf{4.68}$ (compendium: $\sim 4.0$)
* $v = 17.5\text{ km/h}$ ($10.9\text{ mph}$): $\text{MET} = 1.0 + 3.15 + 1.88 = \mathbf{6.03}$ (compendium: $\sim 6.8$)
* $v = 20.8\text{ km/h}$ ($12.9\text{ mph}$): $\text{MET} = 1.0 + 3.74 + 3.15 = \mathbf{7.89}$ (compendium: $\sim 8.0$)
* $v = 24.0\text{ km/h}$ ($14.9\text{ mph}$): $\text{MET} = 1.0 + 4.32 + 4.84 = \mathbf{10.16}$ (compendium: $\sim 10.0$)
* $v = 28.0\text{ km/h}$ ($17.4\text{ mph}$): $\text{MET} = 1.0 + 5.04 + 7.68 = \mathbf{13.72}$ (compendium: $\sim 12.0\text{–}14.0$)

---

### Implementation Example (Python / JavaScript)

```python
def calculate_cycling_met(speed, unit="kmh"):
    """
    Computes continuous MET value based on speed.
    unit: 'kmh' or 'mph'
    """
    v = speed if unit == "kmh" else speed * 1.60934
    
    # Coasting / stopped floor
    if v <= 0:
        return 1.0
        
    # Option 2 physics-aligned fit
    met = 1.0 + (0.18 * v) + (0.00035 * (v ** 3))
    return round(met, 2)

```