namespace BookingManager.Services;

/// <summary>写真の出典（docs/image-credits.md と同じ内容）。CC BY の写真は、サイトに出典を表示する必要がある。</summary>
public static class ImageCredits
{
    public sealed record Credit(string File, string Title, string Artist, string License, string Url);

    public static IReadOnlyDictionary<string, Credit[]> ByTheme { get; } = new Dictionary<string, Credit[]>
    {
        ["yoga"] =
        [
            new("hero.jpg", "The Views From Your Private Yoga Studio (194407539).jpeg", "Bali Real Estate", "CC0", "https://commons.wikimedia.org/wiki/File:The_Views_From_Your_Private_Yoga_Studio_(194407539).jpeg"),
            new("menu-trial.jpg", "Closeup of the woman on a yoga mat stretching her hips. (50398220748).jpg", "Nenad Stojkovic", "CC BY 2.0", "https://commons.wikimedia.org/wiki/File:Closeup_of_the_woman_on_a_yoga_mat_stretching_her_hips._(50398220748).jpg"),
            new("menu-morning.jpg", "Woman stretching on yoga mat near dumbbell and water bottle.jpg", "Shixart1985", "CC BY 2.0", "https://commons.wikimedia.org/wiki/File:Woman_stretching_on_yoga_mat_near_dumbbell_and_water_bottle.jpg"),
            new("menu-night.jpg", "Top view of a woman stretching on a yoga mat.jpg", "Shixart1985", "CC BY 2.0", "https://commons.wikimedia.org/wiki/File:Top_view_of_a_woman_stretching_on_a_yoga_mat.jpg"),
            new("menu-personal.jpg", "Woman sitting on a yoga mat and stretching. Pink plastic water bottle next to her.jpg", "Shixart1985", "CC BY 2.0", "https://commons.wikimedia.org/wiki/File:Woman_sitting_on_a_yoga_mat_and_stretching._Pink_plastic_water_bottle_next_to_her.jpg"),
        ],
        ["salon"] =
        [
            new("hero.jpg", "Hair salon - Arlington, MA.jpg", "Daderot", "CC0", "https://commons.wikimedia.org/wiki/File:Hair_salon_-_Arlington,_MA.jpg"),
            new("menu-cut.jpg", "Salon de Coiffure Le Temps d’une Coupe Estrablin 06.jpg", "Jlgay38", "CC BY 4.0", "https://commons.wikimedia.org/wiki/File:Salon_de_Coiffure_Le_Temps_d%E2%80%99une_Coupe_Estrablin_06.jpg"),
            new("menu-color.jpg", "Salon de Coiffure Le Temps d’une Coupe Estrablin 07.jpg", "Jlgay38", "CC BY 4.0", "https://commons.wikimedia.org/wiki/File:Salon_de_Coiffure_Le_Temps_d%E2%80%99une_Coupe_Estrablin_07.jpg"),
            new("menu-treatment.jpg", "Inside the Hair Salon (5577833869).jpg", "johnrosman", "CC BY 2.0", "https://commons.wikimedia.org/wiki/File:Inside_the_Hair_Salon_(5577833869).jpg"),
            new("gallery.jpg", "Various professional haircutting scissors from different companies, some hand-forged like a Samurai sword and costing up to about 2.000 USD.jpg", "Pittigrilli", "CC0", "https://commons.wikimedia.org/wiki/File:Various_professional_haircutting_scissors_from_different_companies,_some_hand-forged_like_a_Samurai_sword_and_costing_up_to_about_2.000_USD.jpg"),
        ],
        ["seitai"] =
        [
            new("hero.jpg", "Lounge at the Spa at Silver Legacy - 2021-11-14 - Sarah Stierch 01.jpg", "Missvain", "CC BY 4.0", "https://commons.wikimedia.org/wiki/File:Lounge_at_the_Spa_at_Silver_Legacy_-_2021-11-14_-_Sarah_Stierch_01.jpg"),
            new("menu-standard.jpg", "The opposition changing room at Anfield.jpg", "Ben Sutherland from Forest Hill, London, European Union", "CC BY 2.0", "https://commons.wikimedia.org/wiki/File:The_opposition_changing_room_at_Anfield.jpg"),
            new("menu-back.jpg", "2008, massage accessories from Japan.jpg", "Syced", "CC0", "https://commons.wikimedia.org/wiki/File:2008,_massage_accessories_from_Japan.jpg"),
            new("menu-first.jpg", "Barcelona 303.JPG", "JoJan", "CC BY 3.0", "https://commons.wikimedia.org/wiki/File:Barcelona_303.JPG"),
        ],
    };
}
