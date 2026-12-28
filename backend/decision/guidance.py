"""Condition trees for Bengaluru-oriented household guidance. See README for sources."""
DRY = "Dry waste collection or a Dry Waste Collection Centre (DWCC) that accepts this material."
WET = "Segregated wet waste collection."
SPECIAL = "Contact the municipal hazardous waste service for instructions before moving it."
EWASTE = "An authorised e-waste recycler or manufacturer take-back service."
CHECK = "Ask the local waste collector which stream accepts this item."
BINS = {"blue_dry": "dry_waste", "green_wet": "wet_waste",
        "red_hazardous": "hazardous_waste", "unknown": "unknown"}


def plan(action, destination, *steps, marker="unknown", warning=None):
    assert destination and len(steps) >= 2
    text = "\n".join(f"{i}. {step}" for i, step in enumerate(steps, 1))
    return dict(category=BINS[marker], action=action, bin_type=marker,
                steps=list(steps), destination=destination, warning=warning,
                instruction=f"{text}\nWhere: {destination}")


def dry(*steps):
    return plan("recycle", DRY, *steps, marker="blue_dry")


def wet(*steps):
    return plan("separate_food", WET, *steps, marker="green_wet")


def hazard():
    return plan("get_advice", SPECIAL, "Keep the item separate. Leave chemicals in their original labelled container.",
                "Keep people away from spills. Describe the item and any leak when you call.",
                warning="Do not open, mix, drain, rinse or put in a household bin.")


def liquid_options(residue=False):
    after = ("Once dry, choose Clean dry or Soiled for the remaining item." if residue else
             "For an intact food container, select Empty after removing the contents.")
    return {
        "plain_water": plan("empty_water", "Reuse clean water at home. Check the empty container separately.",
                            "Only proceed if this is known clean water.", "Pour it into a vessel for watering plants.", after),
        "soft_drink": plan("separate_drink", "Local food waste service if it accepts liquids. Otherwise ask the collector.",
                           "Keep the drink sealed until a collector confirms acceptance.", "Use the vessel they specify. Wipe sticky residue from the emptied container.", after),
        "milk": plan("separate_milk", "A food waste service that explicitly accepts dairy liquids.",
                     "Keep unwanted milk sealed until the service confirms how to hand it over.", "Wipe milk residue from the empty container. Keep milk out of street drains.", after),
        "cooking_oil": plan("collect_oil", "Used cooking oil collector or participating oil take-back point.",
                            "Let cooking oil cool completely.", "Keep it in a closed, labelled, leakproof container.",
                            "Wipe traces off the empty food container with paper. Ask about oily paper separately.",
                            warning="Keep oil out of drains and ground water."),
        "chemical": hazard(), "unknown_liquid": hazard(),
    }


def liquid_prompt():
    return plan("identify_liquid", "Keep the item aside until the contents are identified.",
                "Read the label without opening it.", "Choose the liquid below. If unsure, choose Unknown liquid.")


def container(label):
    prep = {
        "bottle": "Separate the cap if your collector requests it. Check glass or plastic acceptance.",
        "cup": "Keep reusable cups. Check acceptance of coated cups and separate lids.",
        "glass_jar": "Reuse intact jars or separate the metal lid as requested.",
        "plastic_container": "Remove seals. Reuse only if designed for reuse.",
        "milk_carton": "Check for a composite carton collection stream before flattening.",
        "milk_pouch": "Keep the corner attached. Check acceptance of flexible milk film.",
        "soda_can": "Leave tabs attached. Only use this route for ordinary drink cans.",
        "tin_can": "Avoid sharp rims. Keep loose lids safely contained.",
    }[label]
    choices = {
        "empty": dry("Confirm it held only food or drink. Wipe out drops and air-dry.", prep, "Hand over separately if accepted."),
        "contains_liquid": liquid_prompt(),
        "food_residue": dry("Scrape ordinary food scraps into wet waste.",
                            "Wipe off residue. Lightly rinse washable food containers only, then air-dry.", prep,
                            "If still soiled, keep separate and ask the collector."),
        "broken": plan("check_damage", "Ask the collector for a safe route for broken or sharp waste.",
                       "Keep people away from sharp edges.", "Do not handle shards with bare hands or put them loose in a bin."),
        "chemical_or_unsure": hazard(),
    }
    if label in {"soda_can","tin_can"}:
        choices["pressurised"] = plan("special_collection", SPECIAL, "Keep away from heat.",
                                       "Leave sealed. Do not puncture, crush or vent.")
    return choices


def electronics(label):
    danger = plan("hazardous_drop_off", "Call the manufacturer or hazardous waste service before transport.",
                  "Stop use and charging. Keep away from the item.",
                  "If hot, smoking or burning, move away and call emergency services.",
                  marker="red_hazardous", warning="Do not touch leaks, pierce, dismantle or bin it.")
    if label == "battery":
        return {"intact": plan("battery_collection", "A battery collection point that accepts this battery type.",
                               "Check the battery label. Keep each intact loose battery in a separate bag.",
                               "Cover exposed terminals with nonconductive tape. Hand over separately.",
                               marker="red_hazardous", warning="Keep batteries out of household bins."),
                "damaged": danger, "leaking": danger, "swollen_or_hot": danger}
    prep = "Keep built-in cells in place. Ask the receiver about removable batteries."
    if label in {"cell_phone","tablet","laptop","camera","printer"}:
        prep = "If safe and working, back up and erase personal data. Remove personal storage cards."
    elif label in {"phone_charger","usb_cable","keyboard","mouse","headphones"}:
        prep = "Bundle loose cords separately. Do not strip wires or open housings."
    elif label in {"computer_monitor","electric_fan"}:
        prep = "Keep the unit intact. Arrange bulky e-waste pickup if needed."
    return {"working": plan("reuse", "A repair, resale or donation service accepting working equipment.",
                            "Keep using it if safe. Confirm the recipient wants it.", prep),
            "broken": plan("e_waste_drop_off", EWASTE, "Stop using it. Keep the unit intact.", prep,
                           "Arrange take-back. Do not open battery packs.", marker="red_hazardous"),
            "wet_or_spilled": plan("get_advice", "Qualified repair service or authorised e-waste service.",
                                   "Stay clear of wet mains equipment. Do not touch plugs or liquid.",
                                   "Do not charge, power on or apply heat. Get professional advice before moving it."),
            "battery_damage": danger}


def options(label, group):
    if group == "electronics" or label == "battery":
        return electronics(label)
    if label in {"bottle","cup","glass_jar","plastic_container","milk_carton","milk_pouch","soda_can","tin_can"}:
        return container(label)
    if group == "food" or label == "banana_peel":
        prep = "Remove packaging, stickers and ties. Keep plastic out of the scraps."
        if label in {"cooked_rice","pizza","sandwich"}:
            prep = "Separate food from foil, boxes and cutlery. Keep free liquids separate."
        if label in {"eggshell","banana_peel","orange_peel"}:
            return {"fresh": wet(prep, "Collect shells or peels with kitchen scraps."),
                    "spoiled": wet(prep, "Keep covered until wet waste pickup."), "chemical_spill": hazard()}
        return {"still_edible": plan("keep_food", "Home use or a food-sharing service that accepts it.",
                                     "Keep it only if you know it is safe.", "Check storage and acceptance before sharing."),
                "scraps": wet(prep, "Place discarded food in a covered wet waste container."),
                "spoiled": wet("Do not donate spoiled food.", prep, "Keep covered for pickup."),
                "chemical_spill": hazard()}
    if group == "paper" or label == "book":
        prep = {"cardboard":"Flatten clean boxes. Remove plastic inserts.",
                "book":"Separate removable covers and plastic sleeves.",
                "notebook":"Remove plastic covers and metal spirals if easy.",
                "envelope":"Remove any plastic window if possible.",
                "magazine":"Remove plastic wrapping. Check coated paper acceptance.",
                "egg_carton":"Confirm this is moulded paper, not foam or plastic."}.get(label,"Remove plastic wrapping and non-paper inserts.")
        return {"usable": plan("reuse", "Reuse at home or donate to a willing recipient.",
                               "Check it is clean and usable.", "Remove personal details before sharing."),
                "clean_dry": dry(prep, "Keep paper dry and separate for collection."),
                "wet_with_water": plan("dry_first", "Paper collection if dry, clean and accepted.",
                                       "Air-dry separately. Do not soak paper.", prep, "Keep mouldy material out of clean paper."),
                "food_soiled": plan("sort_parts", CHECK, "Scrape food into wet waste.",
                                    "Separate clean dry sections for paper collection. Keep greasy pieces apart."),
                "unknown_spill": hazard()}
    if group == "reuse":
        return {"usable": plan("donate", "A donation or reuse centre accepting this item.",
                               "Empty pockets and remove personal items.", "Clean according to the care label and dry before donation."),
                "torn": plan("repair", "Repair shop or textile and accessory recovery service.",
                             "Check whether it can be repaired.", "Keep dry. Confirm acceptance of shoes, bags or mixed fabrics first."),
                "wet_with_water": plan("dry_first", "Reuse at home or an accepting donation centre.",
                                       "Follow the care label. Dry completely.", "Check for mould or damage before donation."),
                "chemical_spill": hazard()}
    if group != "packaging":
        raise ValueError(f"Missing guidance for {label}")
    prep = {"plastic_bag":"Remove contents and keep film together.",
            "food_wrapper":"Shake out crumbs. Check multilayer packaging acceptance.",
            "bottle_cap":"Keep small caps together as requested by the collector.",
            "aluminium_foil":"Remove stuck food. Keep clean foil separate from plastic film.",
            "plastic_straw":"Contain small pieces. Ask if straws are accepted.",
            "toothpaste_tube":"Squeeze out remaining paste for normal use. Check tube take-back options."}[label]
    return {"clean_dry": dry(prep, "Keep dry. Confirm acceptance before handover."),
            "soiled": plan("sort_parts", CHECK, prep, "Wipe ordinary residue off if safe. Keep greasy or coated items separate."),
            "liquid_residue": liquid_prompt(),
            "chemical_or_unsure": hazard()}


def build_rule(label, group, default):
    choices = options(label, group)
    nested = {}
    parent = next((k for k in choices if k in {"contains_liquid","liquid_residue"}), None)
    if parent:
        nested = liquid_options(parent == "liquid_residue")
        choices[parent]["next_conditions"] = list(nested)
    initial = plan("choose_condition", "Choose a condition to see the collection route.",
                   "Check that the object matches. Rescan if it does not.",
                   "Select its condition below. Do not open unidentified containers.")
    if label in {"battery","power_bank"}:
        initial["warning"] = "If swollen, leaking or hot, stay back. Do not touch or charge."
    conditions = {default:initial, **choices, **nested}
    if label in {"bottle","cup","banana_peel"}:
        conditions["contaminated"] = hazard()
    return dict(default_condition=default, available_conditions=list(choices), conditions=conditions)
