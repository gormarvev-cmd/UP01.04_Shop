using System;
using System.Globalization;

namespace WSUniversalLib
{
    /// <summary>Расчёт объёма закупки с учётом логистических потерь.</summary>
    public static class Calculation
    {
        /// <summary>Возвращает объём закупки, округлённый вверх до целого.</summary>
        /// <param name="categoryId">Категория товара (1 или 2).</param>
        /// <param name="supplierId">Поставщик (1 или 2).</param>
        /// <param name="count">Положительное количество товара.</param>
        /// <param name="price">Цена за единицу до скидки.</param>
        /// <param name="discount">Скидка в процентах от 0 до 100 включительно.</param>
        /// <returns>Количество условных единиц или -1 при ошибке данных либо переполнении.</returns>
        public static int GetQuantityForOrder(
            int categoryId, int supplierId, int count, float price, float discount)
        {
            if (count <= 0 || !float.IsFinite(price) || price <= 0 ||
                !float.IsFinite(discount) || discount < 0 || discount > 100)
                return -1;

            decimal factor = categoryId switch { 1 => 2.3m, 2 => 4.5m, _ => 0m };
            decimal loss = supplierId switch { 1 => 0.001m, 2 => 0.005m, _ => -1m };
            if (factor == 0 || loss < 0) return -1;
            if (discount == 100) return 0;

            try
            {
                decimal unitPrice = ToDecimal(price) * (1m - ToDecimal(discount) / 100m);
                decimal volume = count * unitPrice * factor;
                decimal result = Math.Ceiling(volume / (1m - loss));
                // Положительная цена может быть меньше минимального шага decimal.
                if (result == 0) return 1;
                return result > int.MaxValue ? -1 : (int)result;
            }
            catch (OverflowException)
            {
                return -1;
            }
        }

        // Сохраняем десятичную запись параметра без зависимости от языка системы.
        private static decimal ToDecimal(float number) =>
            decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
